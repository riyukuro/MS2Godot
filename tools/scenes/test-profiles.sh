#!/bin/bash
# tools/scenes/test-profiles.sh: tests how run-all.sh makes and removes the profiles of the scenes that start from the shared client
# cache, with a fake engine and a fake seed (no GPU, no display, no game data). It checks that
#   - the profiles are made below SCENES_PROFILE_ROOT (the seed's disk) and none is left in the scenes' folders,
#   - a profile that a later run of the same scene reads (the row's one folder) stays until the scene's last run,
#   - a profile of its own for each run (@RUN@ in the row) is gone before the next run starts,
#   - a scene that failed leaves nothing there either (its log is in the scene's folder),
#   - a run that writes into a linked file of the seed in place turns the list red, one that replaces the file does not.
# Prints one line per case and "scenes profiles: ok" when all hold.
set -u
here=$(cd "$(dirname "$0")" && pwd)
base=${TMPDIR:-$(dirname "$(cd "$here/../.." && pwd)")/tmp}
mkdir -p "$base"
work=$(mktemp -d "$base/profiles-test.XXXXXX") || exit 2
trap 'rm -rf "$work"' EXIT
fail=0
ok() { echo "ok   $1"; }
bad() { echo "FAIL $1"; fail=1; }
# a tree with run-all.sh, a scenes.tsv of three rows and an empty game folder
tree=$work/tree; mkdir -p "$tree/tools/scenes" "$tree/game" "$work/bin" "$work/seed/files/a" "$work/root"
cp "$here/run-all.sh" "$tree/tools/scenes/"
printf 'shared\t-\tSEED_UIGEN=1 XDG_DATA_HOME=@TMP@/xdg\t--one ;; --two\t\t\n' > "$tree/tools/scenes/scenes.tsv"
printf 'own\t-\tSEED_UIGEN=1 XDG_DATA_HOME=@TMP@/xdg@RUN@\t--one ;; --two\t\t\n' >> "$tree/tools/scenes/scenes.tsv"
printf 'plain\t-\t\t\t\t\n' >> "$tree/tools/scenes/scenes.tsv"
printf 'broken\t-\tSEED_UIGEN=1 XDG_DATA_HOME=@TMP@/xdg\t--one ;; --two\t\t\n' >> "$tree/tools/scenes/scenes.tsv"
printf 'cache\n' > "$work/seed/files/a/x.bin"; : > "$work/seed/stamps.tsv"
# the fake seed script: "seed -" names the seed, "fill DIR" links it into DIR/.../uigen like the real one
cat > "$work/seed.sh" <<EOS
#!/bin/bash
case \$1 in
  seed) echo "$work/seed";;
  fill) U=\$2/godot/app_userdata/MS2Godot/uigen; [ -e "\$U" ] || { mkdir -p "\$(dirname "\$U")" && cp -al "$work/seed/files" "\$U"; };;
esac
EOS
# the fake engine: the engine check passes; a scene run notes which profile folders exist, then behaves as FAKE_MODE says
cat > "$work/bin/godot-mono" <<'EOS'
#!/bin/bash
case " $* " in *" --engine-check "*) exit 0;; esac
echo "$XDG_DATA_HOME $* :: $(ls "$PROFILE_ROOT"/*/ 2>/dev/null | tr '\n' ' ')" >> "$FAKE_LOG"
U=$XDG_DATA_HOME/godot/app_userdata/MS2Godot/uigen
[ -e "$U/a/x.bin" ] && echo "linked" >> "$FAKE_LOG"
echo seen > "$XDG_DATA_HOME/settings"
case ${FAKE_MODE:-} in
  inplace) echo changed >> "$U/a/x.bin";;
  replace) echo new > "$U/a/x.bin.new" && mv "$U/a/x.bin.new" "$U/a/x.bin";;
  fail) echo "FAIL: on purpose"; exit 1;;
esac
exit 0
EOS
chmod +x "$work/bin/godot-mono" "$work/seed.sh"
# run <mode> <scenes...>: one run-all of the fake tree; the output in $work/out, its result in rc
run() {
  local mode=$1; shift
  rm -rf "$work/out" "$work/root"/*; : > "$work/log"
  PATH="$work/bin:$PATH" DISPLAY=:9999 MS2_DATA="$work/data" MS2_NIFXML=/dev/null SCENES_OUT="$work/out" \
    SCENES_UIGEN_SEED="$work/seed.sh" SCENES_PROFILE_ROOT="$work/root" PROFILE_ROOT="$work/root" FAKE_LOG="$work/log" FAKE_MODE=$mode \
    bash "$tree/tools/scenes/run-all.sh" "$@" > "$work/run.out" 2>&1
  rc=$?
}
left() { find "$work/root" -mindepth 1 2>/dev/null | head -3 | tr '\n' ' '; }
inout() { find "$work/out" -name 'xdg*' -o -name profile 2>/dev/null | head -3 | tr '\n' ' '; }

run "" shared
[ $rc = 0 ] && [ "$(grep -c linked "$work/log")" = 2 ] && ok "shared: both runs start from the linked cache" || bad "shared: rc $rc, log $(tr '\n' '|' < "$work/log")"
[ "$(grep -c "^$work/root/" "$work/log")" = 2 ] && grep -- "--two" "$work/log" | grep -q ":: .*shared" \
  && ok "shared: the profile is below the seed's folder while the second run reads it" || bad "shared: the second run did not see its profile under the root"
[ -z "$(left)" ] && [ -z "$(inout)" ] && ok "shared: nothing is left on either disk" || bad "shared: left $(left) $(inout)"

run "" own
[ $rc = 0 ] && ok "own: rc 0" || bad "own: rc $rc"
# the second run's listing of the root must not show the first run's folder (xdg1)
second=$(grep -- "--two" "$work/log")
[[ $second != *xdg1* ]] && [[ $second == *own* ]] && ok "own: the first run's profile is gone before the second starts" || bad "own: second run saw: $second"
[ -z "$(left)" ] && [ -z "$(inout)" ] && ok "own: nothing is left" || bad "own: left $(left) $(inout)"

run "" plain
[ $rc = 0 ] && [ -z "$(left)" ] && [ -z "$(inout)" ] && ok "plain: the default profile is made and removed on the root" || bad "plain: rc $rc, left $(left) $(inout)"
grep -q "^$work/root/[0-9]*/plain/profile " "$work/log" && ok "plain: it ran in a profile folder" || bad "plain: $(cat "$work/log")"

run fail broken
[ $rc = 1 ] && [ -z "$(left)" ] && [ -z "$(inout)" ] && ok "failed scene: rc 1 and no profile kept" || bad "failed scene: rc $rc, left $(left) $(inout)"

run replace shared
[ $rc = 0 ] && ok "a run that replaces a linked file by a new one: green" || bad "replace: rc $rc $(tail -3 "$work/run.out")"
[ "$(cat "$work/seed/files/a/x.bin")" = cache ] && ok "replace: the seed's file is as it was" || bad "replace: the seed changed"

run inplace shared
[ $rc = 1 ] && grep -q "shared client cache changed" "$work/out/results.tsv" && ok "a write in place into a linked file: red, says so" || bad "inplace: rc $rc $(tail -3 "$work/run.out")"

# without an answer to "seed -" (an older script) the profiles stay in the scenes' folders as before
printf '#!/bin/bash\n[ "$1" = fill ] && { U=$2/godot/app_userdata/MS2Godot/uigen; mkdir -p "$(dirname "$U")" && cp -al "%s/seed/files" "$U"; }\nexit 0\n' "$work" > "$work/oldseed.sh"
rm -rf "$work/out"; : > "$work/log"
PATH="$work/bin:$PATH" DISPLAY=:9999 MS2_DATA="$work/data" MS2_NIFXML=/dev/null SCENES_OUT="$work/out" SCENES_UIGEN_SEED="$work/oldseed.sh" \
  PROFILE_ROOT="$work/root" FAKE_LOG="$work/log" bash "$tree/tools/scenes/run-all.sh" plain > "$work/run.out" 2>&1
[ $? = 0 ] && [ -z "$(inout)" ] && ok "an older seed script: as before, the profile in the scene's folder, removed after a pass" || bad "old seed script: $(tail -3 "$work/run.out")"
[ "$fail" = 0 ] && echo "scenes profiles: ok"
exit "$fail"
