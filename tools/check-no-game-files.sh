#!/usr/bin/env bash
# Refuses game files, decompiled Fez code, app builds, keys, big files, Windows
# account paths and personal commit emails.
#   check-no-game-files.sh         what is staged (pre-commit hook)
#   check-no-game-files.sh --all   every file and commit in the history (pre-push hook, GitHub)
# It is a safety net. Still look at what you commit.
set -uo pipefail
cd "$(git rev-parse --show-toplevel)" || exit 2

max=$((5 * 1024 * 1024))
bad=0
fail() { echo "BLOCKED: $1" >&2; bad=1; }
noreply='^([^@ ]+@users\.noreply\.github\.com|noreply@github\.com)$'

bad_path='(^|/)(content|decompiled|ilspy|game|gamefiles|fez-game|import|patched[^/]*)/'
bad_path+='|\.(pak|xnb|xwb|xsb|xgs|ogg|exe|dll|so|zip|7z|rar|apk|aab|idsig|keystore|jks|p12|pfx|pem)$'
bad_path+='|\.decompiled\.cs$|(^|/)(fez\.exe\.config|changelog\.txt|gamecontrollerdb\.txt|installscript\.vdf|saveslot[^/]*|keystore\.properties|local\.properties|\.env)$'

decompiled='^[[:space:]]*// *(Decompiled with|Token: 0x[0-9A-F]+ RID|Assembly location:)'
decompiled+='|^// [A-Za-z.]+, Version=[0-9.]+, Culture=[a-z]+, PublicKeyToken='
decompiled+='|^[[:space:]]*namespace[[:space:]]+(FezGame|FezEngine|Common|ContentSerialization|EasyStorage)([.;{[:space:]]|$)'
user_path='([A-Za-z]:|/[A-Za-z])[\\/]+Users[\\/]+[A-Za-z0-9]'
key='BEGIN [A-Z ]*PRIVATE KEY'

list=$(mktemp) blob=$(mktemp)
trap 'rm -f "$list" "$blob"' EXIT

# Lines of "blob-id<TAB>path".
if [ "${1:-}" = "--all" ]; then
  [ "$(git rev-parse --is-shallow-repository)" = "false" ] || { echo "Needs the full history (shallow clone)." >&2; exit 2; }
  git -c core.quotepath=off log HEAD --root -m --raw --no-abbrev --no-renames --diff-filter=d --format= |
    awk -F'\t' '{split($1, a, " "); print a[4] "\t" $2}' | sort -u > "$list" || exit 2
  while read -r hash author committer; do
    for e in "$author" "$committer"; do
      [[ $e =~ $noreply ]] || fail "commit $hash has an email that is not a GitHub noreply address"
    done
  done < <(git log HEAD --format='%h %ae %ce')
else
  git -c core.quotepath=off diff --cached --raw --no-abbrev --no-renames --diff-filter=d |
    awk -F'\t' '{split($1, a, " "); print a[4] "\t" $2}' > "$list" || exit 2
  for who in GIT_AUTHOR_IDENT GIT_COMMITTER_IDENT; do
    e=$(git var $who | sed 's/.*<\(.*\)>.*/\1/')
    [[ $e =~ $noreply ]] || fail "your commit email is not a GitHub noreply address (git config user.email)"
  done
fi

n=0
while IFS=$'\t' read -r id path; do
  n=$((n + 1))
  echo "$path" | grep -qiE "$bad_path" && fail "$path (game file, build, key or decompiled folder)"
  if ! git cat-file blob "$id" > "$blob" 2>/dev/null; then fail "$path (cannot be read, submodules are not allowed)"; continue; fi
  [ "$(wc -c < "$blob")" -le $max ] || fail "$path (over 5 MB)"
  case "$(head -c 4 "$blob" | od -An -tx1 | tr -d ' \n')" in
    4d5a*) fail "$path (Windows program or DLL)" ;;
    504b0304) fail "$path (zip or APK)" ;;
    4f676753) fail "$path (Ogg audio)" ;;
    584e42*) fail "$path (XNA content)" ;;
    7f454c46) fail "$path (native library)" ;;
  esac
  # Our own MonoMod patches (*.mm.cs) have to use Fez's namespaces.
  case "$path" in *.cs) [[ $path == *.mm.cs ]] || { tr -d '\r' < "$blob" | sed '1s/^\xEF\xBB\xBF//' | grep -qE "$decompiled" && fail "$path (looks like decompiled Fez code)"; } ;; esac
  grep -qaiE "$user_path" "$blob" && fail "$path (has a Windows user folder path)"
  grep -qaE "$key" "$blob" && fail "$path (has a private key)"
done < "$list"

[ $bad = 0 ] && echo "Game file check passed: $n file version(s) checked."
exit $bad
