# shellcheck shell=bash
# Sourced by the PreToolUse hooks that read a Bash command (scripts/graph-hint.sh,
# scripts/issue-label-guard.sh, scripts/verify-guard.sh, scripts/dod-reviewer-bash.sh).
# Fails with the reason on stderr under a bash older than 4.4, which can't run them;
# a hook that blocks then exits 2, since any other failure lets the call through.
#
# each_command <command> <function>: splits the command into words the way the
# shell does and calls the function with the words of each simple command.
# - Quotes: single, double, $'...' and backslashes; a backslash before a newline
#   continues the line.
# - A command ends at every newline, `;`, `|`, `&` or parenthesis outside quotes.
# - $(...), <(...) and >(...), in double quotes too, are commands of their own,
#   read before the one they stand in, whose word shows them as `$()`.
# - Left out: comments, heredoc bodies, redirects with their targets, the patterns
#   of a `case`, and the elements of an array, whose word shows them as `()`.
# - `[[ ... ]]` is one command, whatever stands in it.
#
# While the function runs:
# - `piped` is true when the command reads a pipe (it follows `|` or `|&`, a line
#   break after one included), false after `||`.
# - `subshell` names the shell it runs in: `0`, and `<name>.<number>` for one
#   opened in <name> by a parenthesis or a substitution.
# - `operator` is what ends the command: `;` (a newline too), `&`, `&&`, `|`, `||`,
#   or `(` or `)`.
# - `detached` is true when it is part of a pipeline, so that it runs in a shell of
#   its own.
#
# Fails, without a call, when the command was not read to its end: awk's last output
# is a marker, and its exit status counts for nothing, since bash can forget it.
#
# block_unread: what a hook that blocks runs when each_command fails. Says so on
# stderr and exits 2.
#
# Limits: backticks are ordinary text, and `((` always starts arithmetic. In
# `$[...]` and an array index, `<<` starts a heredoc.
if ((BASH_VERSINFO[0] * 100 + BASH_VERSINFO[1] < 404)); then
  echo "The hooks of this repository need bash 4.4 or newer, and \`env bash\` finds $BASH_VERSION. Ask the user to run: brew install bash" >&2
  return 1
fi

block_unread() {
  echo 'The hook could not read the command. Try again.' >&2
  exit 2
}

each_command() {
  local each=$2 words=() fields=() field
  local piped=false subshell=0 operator='' detached=false
  # Fields end with \001: `w<word>`, and `c<piped> <subshell> <operator> <detached>`
  # after a command's last word. The last field is the marker `e`.
  mapfile -t -d $'\001' fields < <(printf '%s\n' "$1" | LC_ALL=C awk '
    function open(kind) { mode[++top] = kind }
    function add(text) { word[shell] = word[shell] text; started[shell] = 1 }
    function drop_word() { word[shell] = ""; started[shell] = target[shell] = 0 }

    # Whether the first words of the command, up to the last, are keywords a command follows.
    function after_keywords(last,  n) {
      for (n = 1; n <= last; n++) if (list[shell, n] !~ /^(if|then|elif|else|while|until|do|!|\{|time)$/) return 0
      return 1
    }

    # inside[shell] is what the shell reads when it is no command: "test" in [[ ]],
    # "pattern" before the ) of a case, "array" in name=( ).
    function end_word(  text) {
      if (!started[shell]) return
      text = word[shell]
      if (inside[shell] == "pattern") {
        if (text == "esac" && !patterns[shell]) leave_case()
        patterns[shell]++
      }
      else if (!target[shell] && inside[shell] != "array") add_word(text)
      drop_word()
    }
    function add_word(text,  n) {
      n = ++count[shell]
      list[shell, n] = text
      if (inside[shell] == "test") { if (text == "]]") inside[shell] = "" }
      else if (text == "[[" && after_keywords(n - 1)) inside[shell] = "test"
      else if (text == "in" && n > 2 && list[shell, n - 2] == "case" && after_keywords(n - 3)) {
        cases[shell]++
        count[shell] = 0
        read_pattern()
      }
      else if (text == "esac" && n == 1 && cases[shell]) leave_case()
    }
    function read_pattern() { inside[shell] = "pattern"; patterns[shell] = 0 }
    function leave_case() { cases[shell]--; inside[shell] = "" }

    function end_command(operator,  n) {
      end_word()
      target[shell] = 0
      if (inside[shell] != "") return
      if (count[shell]) {
        for (n = 1; n <= count[shell]; n++) printf "w%s\001", list[shell, n]
        printf "c%s %s %s %s\001", (piped[shell] ? "true" : "false"), name[shell], operator, (chained[shell] || operator == "|" ? "true" : "false")
        count[shell] = piped[shell] = chained[shell] = 0
      }
      if (operator == "|") chained[shell] = 1
    }

    function enter(reads_pipe, substitutes) {
      shell++
      name[shell] = name[shell - 1] "." (++opened)
      piped[shell] = reads_pipe
      substitution[shell] = substitutes
      count[shell] = chained[shell] = cases[shell] = 0
      inside[shell] = ""
      drop_word()
      open("command")
    }
    function leave() {
      top--
      if (substitution[shell--]) add(")"); else chained[shell] = 0
    }
    function substitute() { add("$("); enter(0, 1) }
    function arithmetic() { open("math"); parens[top] = 2 }

    # The character at i and those after it up to one of the stops.
    function text(stops,  from) {
      from = i
      while (i < len && !index(stops, ch[i + 1])) i++
      add(substr($0, from, i - from + 1))
    }

    function escape(m) {
      if (i == len) {
        if (m == "ansi") add("\\"); else continued = 1
        return
      }
      i++
      if (m == "double") add((index("\"\\$`", ch[i]) ? "" : "\\") ch[i])
      else if (m == "ansi") add(ch[i] == "n" ? "\n" : ch[i] == "t" ? "\t" : ch[i])
      else add(ch[i])
    }

    function heredoc(  quote, end, quoted, c) {
      i++
      strip[last + 1] = (ch[i + 1] == "-")
      if (strip[last + 1]) i++
      while (i < len && index(" \t", ch[i + 1])) i++
      for (; i < len; i++) {
        c = ch[i + 1]
        if (quote != "") { if (c == quote) quote = ""; else end = end c }
        else if (c == "\047" || c == "\"") { quote = c; quoted = 1 }
        else if (c == "\\") { i++; end = end ch[i + 1] }
        else if (index(" \t;&|()<>", c)) break
        else end = end c
      }
      if (end != "" || quoted) delimiter[++last] = end
    }

    function redirect(c) {
      if (ch[i + 1] == "(") { i++; substitute(); return }
      if (word[shell] ~ /^([0-9]+|\{[A-Za-z_][A-Za-z0-9_]*\})$/) drop_word(); else end_word()
      if (c == "<" && ch[i + 1] == "<" && ch[i + 2] != "<") { heredoc(); return }
      while (i < len && index("<>&|", ch[i + 1])) i++
      target[shell] = 1
    }

    # A character that is an operator in a command, where the shell reads none.
    function literal_operator(c) {
      if (inside[shell] == "test") { add(c); return }
      end_word()
      if (c == ")" && inside[shell] == "pattern") inside[shell] = ""
      else if (c == ")" && inside[shell] == "array") { inside[shell] = ""; add(array[shell] "()") }
    }

    # Whether the word so far is the one that ends what the shell reads instead of a command.
    function closes() {
      return (inside[shell] == "test" && word[shell] == "]]") || (inside[shell] == "pattern" && word[shell] == "esac" && !patterns[shell])
    }

    function command(c) {
      if (index(";&|()<>", c) && closes()) end_word()
      if (c == "\047" || c == "\"") { add(""); open(c == "\"" ? "double" : "single") }
      else if (c == "$" && ch[i + 1] == "\047") { i++; add(""); open("ansi") }
      else if (c == " " || c == "\t") end_word()
      else if (c == "#" && !started[shell]) i = len
      else if (inside[shell] != "" && index(";&|()<>", c) && !(index("<>", c) && ch[i + 1] == "(")) literal_operator(c)
      else if (c == "(" && word[shell] ~ /^[A-Za-z_][A-Za-z0-9_]*(\[.*\])?\+?=$/) { array[shell] = word[shell]; drop_word(); inside[shell] = "array" }
      else if (c == "<" || c == ">") redirect(c)
      else if (c == "&" && ch[i + 1] == ">") { end_word(); i++; redirect(">") }
      else if (c == ";") {
        end_command(";")
        if (cases[shell] && i < len && index(";&", ch[i + 1])) { while (i < len && index(";&", ch[i + 1])) i++; read_pattern() }
      }
      else if (c == "&") { end_command(ch[i + 1] == "&" ? "&&" : "&"); if (ch[i + 1] == "&") i++ }
      else if (c == "|") {
        end_command(ch[i + 1] == "|" ? "||" : "|")
        piped[shell] = (ch[i + 1] != "|")
        if (!piped[shell]) i++
      }
      else if (c == "(" && !started[shell] && ch[i + 1] == "(") { i++; add("(("); arithmetic() }
      else if (c == "(") { end_command("("); enter(piped[shell], 0); piped[shell - 1] = 0 }
      else if (c == ")") { end_command(")"); if (shell) leave() }
      else text(" \t;&|()<>\047\"\\$")
    }

    BEGIN { shell = 0; name[0] = "0"; first = 1; open("command") }

    reading {
      line = $0
      if (strip[first]) sub(/^\t+/, "", line)
      if (line "" == delimiter[first] "") first++
      reading = (first <= last)
      next
    }

    {
      len = split($0, ch, "")
      continued = 0
      for (i = 1; i <= len; i++) {
        c = ch[i]
        m = mode[top]
        if (m == "single") { if (c == "\047") top--; else text("\047") }
        else if (c == "\\") escape(m)
        else if (m == "ansi") { if (c == "\047") top--; else text("\047\\") }
        else if (c == "$" && ch[i + 1] == "(" && ch[i + 2] == "(") { i += 2; add("$(("); arithmetic() }
        else if (c == "$" && ch[i + 1] == "(") { i++; substitute() }
        else if (m == "double") { if (c == "\"") top--; else text("\"\\$") }
        else if (m == "math") {
          add(c)
          if (c == "(") parens[top]++
          else if (c == ")" && --parens[top] == 0) top--
        }
        else command(c)
      }
      if (continued) next
      if (mode[top] == "command") { end_command(";"); reading = (first <= last) }
      else if (mode[top] != "math") add("\n")
    }

    END {
      end_command(";")
      while (shell) { leave(); end_command(";") }
      printf "e\001"
    }')
  [ "${fields[*]: -1}" = e ] || return 1
  for field in "${fields[@]}"; do
    case "$field" in
      w*) words+=("${field:1}") ;;
      c*)
        field=${field:1}
        # shellcheck disable=SC2034
        detached=${field##* } field=${field% *}
        # shellcheck disable=SC2034
        operator=${field##* } field=${field% *}
        # shellcheck disable=SC2034
        piped=${field% *} subshell=${field#* }
        "$each" "${words[@]}"
        words=() ;;
    esac
  done
  return 0
}
