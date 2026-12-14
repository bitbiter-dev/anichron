# Sourced by the PreToolUse hooks that read a Bash command (scripts/graph-hint.sh,
# scripts/issue-label-guard.sh, scripts/dod-reviewer-bash.sh).
#
# each_command <command> <function>: splits the command into words the way the
# shell quotes them (single and double quotes, backslashes; a backslash before a
# newline continues the line) and calls the function with the words of each
# simple command, at every newline, `;`, `|`, `&` or parenthesis outside quotes.
each_command() {
  local command=$1 each=$2 words=() word='' in_word=false quote='' length=${#1} at c
  for ((at = 0; at < length; at++)); do
    c=${command:at:1}
    if [ -n "$quote" ]; then
      if [ "$c" = "$quote" ]; then quote=''
      elif [ "$quote" = '"' ] && [ "$c" = '\' ] && [[ "${command:at+1:1}" == [\"\\\$\`] ]]; then word+=${command:at+1:1}; at=$((at + 1))
      else word+=$c; fi
      continue
    fi
    case "$c" in
      \'|\") quote=$c; in_word=true ;;
      \\)
        if [ "${command:at+1:1}" = $'\n' ]; then at=$((at + 1))
        else word+=${command:at+1:1}; in_word=true; at=$((at + 1)); fi ;;
      ' '|$'\t')
        $in_word && words+=("$word"); word=''; in_word=false ;;
      $'\n'|';'|'|'|'&'|'('|')')
        $in_word && words+=("$word"); word=''; in_word=false
        [ "${#words[@]}" -gt 0 ] && "$each" "${words[@]}"
        words=() ;;
      *) word+=$c; in_word=true ;;
    esac
  done
  $in_word && words+=("$word")
  [ "${#words[@]}" -gt 0 ] && "$each" "${words[@]}"
  return 0
}
