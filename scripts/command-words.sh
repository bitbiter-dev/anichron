# shellcheck shell=bash
# Sourced by the PreToolUse hooks that read a Bash command (scripts/graph-hint.sh,
# scripts/issue-label-guard.sh, scripts/verify-guard.sh, scripts/dod-reviewer-bash.sh).
#
# each_command <command> <function>: splits the command into words the way the
# shell quotes them (single and double quotes, backslashes; a backslash before a
# newline continues the line) and calls the function with the words of each
# simple command, at every newline, `;`, `|`, `&` or parenthesis outside quotes.
# While the function runs, `piped` is true when the command reads a pipe (it
# follows `|` or `|&`, a line break after one included), false after `||`.
each_command() {
  local each=$2 words=() word='' in_word=false quote='' escaped=false c prev='' caller_lc_all=${LC_ALL:-}
  local piped=false next=false
  local LC_ALL=C
  while IFS= read -r -d '' -n 1 c; do
    if $escaped; then
      escaped=false
      if [ "$quote" = '"' ]; then
        [[ "$c" == [\"\\\$\`] ]] || word+='\'
        word+=$c
      elif [ "$c" != $'\n' ]; then
        word+=$c; in_word=true
      fi
      continue
    fi
    if [ -n "$quote" ]; then
      if [ "$c" = "$quote" ]; then quote=''
      elif [ "$quote" = '"' ] && [ "$c" = '\' ]; then escaped=true
      else word+=$c; fi
      continue
    fi
    case "$c" in
      \'|\") quote=$c; in_word=true ;;
      \\) escaped=true ;;
      ' '|$'\t')
        $in_word && words+=("$word"); word=''; in_word=false ;;
      $'\n'|';'|'|'|'&'|'('|')')
        $in_word && words+=("$word"); word=''; in_word=false
        if [ "${#words[@]}" -gt 0 ]; then
          piped=$next
          LC_ALL=$caller_lc_all "$each" "${words[@]}"
          next=false
        fi
        if [ "$c" = '|' ]; then
          if [ "$prev" = '|' ]; then next=false; else next=true; fi
        fi
        words=() ;;
      *) word+=$c; in_word=true ;;
    esac
    prev=$c
  done < <(printf '%s' "$1")
  if $escaped; then
    if [ "$quote" = '"' ]; then word+='\'; else in_word=true; fi
  fi
  $in_word && words+=("$word")
  # shellcheck disable=SC2034
  piped=$next
  [ "${#words[@]}" -gt 0 ] && LC_ALL=$caller_lc_all "$each" "${words[@]}"
  return 0
}
