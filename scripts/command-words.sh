# shellcheck shell=bash
# Sourced by the PreToolUse hooks that read a Bash command (scripts/graph-hint.sh,
# scripts/issue-label-guard.sh, scripts/verify-guard.sh, scripts/dod-reviewer-bash.sh).
#
# each_command <command> <function>: splits the command into words the way the
# shell does and calls the function with the words of each simple command.
# - Quotes: single, double, $'...' and backslashes; a backslash before a newline
#   continues the line.
# - A command ends at every newline, `;`, `|`, `&` or parenthesis outside quotes.
# - $(...), <(...) and >(...), in double quotes too, are commands of their own,
#   read before the one they stand in, whose word shows them as `$()`.
# - Left out: comments, heredoc bodies, and redirects with their targets.
#
# While the function runs:
# - `piped` is true when the command reads a pipe (it follows `|` or `|&`, a line
#   break after one included), false after `||`.
# - `subshell` names the shell it runs in: `0`, and `<name>.<number>` for one
#   opened in <name> by a parenthesis or a substitution.
#
# Fails, without a call, when awk does.
#
# Limits: backticks are ordinary text, `((` always starts arithmetic, and the `)`
# of a `case` pattern closes a parenthesis or substitution around the `case`. In
# `$[...]` and an array index, `<<` starts a heredoc.
each_command() {
  local each=$2 words=() fields=() field
  local piped=false subshell=0
  # Fields end with \001: `w<word>`, and `c<piped> <subshell>` after a command's last word.
  mapfile -t -d $'\001' fields < <(printf '%s\n' "$1" | LC_ALL=C awk '
    function open(kind) { mode[++top] = kind }
    function add(text) { word[shell] = word[shell] text; started[shell] = 1 }
    function drop_word() { word[shell] = ""; started[shell] = target[shell] = 0 }
    function end_word() {
      if (!started[shell]) return
      if (!target[shell]) list[shell, ++count[shell]] = word[shell]
      drop_word()
    }
    function end_command(  n) {
      end_word()
      target[shell] = 0
      if (!count[shell]) return
      for (n = 1; n <= count[shell]; n++) printf "w%s\001", list[shell, n]
      printf "c%s %s\001", (piped[shell] ? "true" : "false"), name[shell]
      count[shell] = piped[shell] = 0
    }

    function enter(reads_pipe, substitutes) {
      shell++
      name[shell] = name[shell - 1] "." (++opened)
      piped[shell] = reads_pipe
      substitution[shell] = substitutes
      count[shell] = 0
      drop_word()
      open("command")
    }
    function leave() {
      top--
      if (substitution[shell--]) add(")")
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

    function command(c) {
      if (c == "\047" || c == "\"") { add(""); open(c == "\"" ? "double" : "single") }
      else if (c == "$" && ch[i + 1] == "\047") { i++; add(""); open("ansi") }
      else if (c == " " || c == "\t") end_word()
      else if (c == "#" && !started[shell]) i = len
      else if (c == "<" || c == ">") redirect(c)
      else if (c == "&" && ch[i + 1] == ">") { end_word(); i++; redirect(">") }
      else if (c == ";" || c == "&") end_command()
      else if (c == "|") {
        end_command()
        piped[shell] = (ch[i + 1] != "|")
        if (!piped[shell]) i++
      }
      else if (c == "(" && !started[shell] && ch[i + 1] == "(") { i++; add("(("); arithmetic() }
      else if (c == "(") { end_command(); enter(piped[shell], 0); piped[shell - 1] = 0 }
      else if (c == ")") { end_command(); if (shell) leave() }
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
      if (mode[top] == "command") { end_command(); reading = (first <= last) }
      else if (mode[top] != "math") add("\n")
    }

    END {
      end_command()
      while (shell) { leave(); end_command() }
    }')
  wait "$!" || return 1
  for field in "${fields[@]}"; do
    case "$field" in
      w*) words+=("${field:1}") ;;
      c*)
        field=${field:1}
        # shellcheck disable=SC2034
        piped=${field% *} subshell=${field#* }
        "$each" "${words[@]}"
        words=() ;;
    esac
  done
  return 0
}
