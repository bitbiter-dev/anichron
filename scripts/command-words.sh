# Sourced by the PreToolUse hooks that read a Bash command (scripts/graph-hint.sh,
# scripts/issue-label-guard.sh, scripts/dod-reviewer-bash.sh).
#
# each_command <command> <function>: splits the command into words the way the
# shell quotes them (single and double quotes, backslashes; a backslash before a
# newline continues the line) and calls the function with the words of each
# simple command, at every newline, `;`, `|`, `&` or parenthesis outside quotes.
each_command() {
  local each=$2 words=() word='' in_word=false quote='' escaped=false c caller_lc_all=${LC_ALL:-}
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
        [ "${#words[@]}" -gt 0 ] && LC_ALL=$caller_lc_all "$each" "${words[@]}"
        words=() ;;
      *) word+=$c; in_word=true ;;
    esac
  done < <(printf '%s' "$1")
  if $escaped; then
    if [ "$quote" = '"' ]; then word+='\'; else in_word=true; fi
  fi
  $in_word && words+=("$word")
  [ "${#words[@]}" -gt 0 ] && LC_ALL=$caller_lc_all "$each" "${words[@]}"
  return 0
}
