#!/usr/bin/env bash
# Copies the game files of your own MapleStory 2 client onto a phone with MS2Godot, over a USB cable (Linux and Mac; Windows:
# copy-game-files.bat). It needs adb and USB debugging turned on on the phone. docs/android.md has the steps.
#
#   ./copy-game-files.sh <client folder> [--no-films]
#
# <client folder> is the folder Data or the one it is in. Files that are on the phone already, by name and size, are left
# alone, so after a break start it again. Nothing on this computer is changed. With more than one phone set ANDROID_SERIAL (adb devices).
# For the files of one server beside the first ones: MS2_TO=Data2 ./copy-game-files.sh ...
set -u
app=${MS2_APP:-org.ms2godot.client}      # another build of the app
to=${MS2_TO:-Data}
films=1; from= wrong=
for a in "$@"; do case "$a" in --no-films) films=0 ;; -h|--help) sed -n '2,10s/^# \{0,1\}//p' "$0"; exit 0 ;; --*) wrong=$a ;; *) from=$a ;; esac; done
die() { echo "$*" >&2; exit 1; }
[ -z "$wrong" ] || die "$wrong is not known. $0 <client folder> [--no-films]"
# both become a part of commands on the phone
case "$to" in *[!A-Za-z0-9]*) die "MS2_TO is a folder's name of letters and digits, for example Data2." ;; esac
case "$app" in *[!A-Za-z0-9._]*) die "MS2_APP is an app's package name." ;; esac
[ -n "$from" ] || die "Say where the client is: $0 <client folder> [--no-films]"

data=
for d in "$from" "$from/Data" "$from/Data/Data"; do [ -f "$d/Xml.m2d" ] && { data=$d; break; }; done
[ -n "$data" ] || die "No game files in $from: the folder Data of a MapleStory 2 client has Xml.m2d in it."

here=$(cd "$(dirname "$0")" && pwd)
adb=
for a in "$(command -v adb)" "$here/platform-tools/adb" "$here/adb" "${ANDROID_HOME:-$HOME/Library/Android/sdk}/platform-tools/adb"; do
    [ -n "$a" ] && [ -x "$a" ] && { adb=$a; break; }
done
[ -n "$adb" ] || die "adb is missing. It is in Google's SDK Platform-Tools (developer.android.com/tools/releases/platform-tools): unpack them beside this script."

state=$("$adb" get-state 2>&1 < /dev/null)
[ "$state" = device ] || die "No phone to copy to: $state
Connect it, turn on USB debugging in its developer options and allow this computer on its screen. With more than one phone set ANDROID_SERIAL (adb devices)."
on() { "$adb" shell "$@" < /dev/null | tr -d '\r'; }
[ -n "$(on pm path "$app")" ] || die "MS2Godot is not on this phone. Install it first."

# the app makes its folder at its first start: one made from here it could not read
files=/sdcard/Android/data/$app/files
on monkey -p "$app" -c android.intent.category.LAUNCHER 1 > /dev/null 2>&1
for _ in $(seq 60); do there=$(on "[ -d $files ] && echo yes"); [ "$there" = yes ] && break; sleep 1; done
[ "$there" = yes ] || die "MS2Godot did not make its folder. Start it once on the phone, then start this again."

# each list after its data and the first file the game looks for last: a copy that was broken off never looks whole
list=()
for n in Resource/Exported Resource/Gfx Resource/Image Resource/asset-web-metadata \
         Resource/Model/{Camera,Character,Effect,Item,Map,Npc,Path,Textures,Tool}; do list+=("$n.m2d" "$n.m2h"); done
[ $films = 0 ] || for n in Common Emotion Item; do [ -f "$data/Resource/Movie/$n.m2d" ] && list+=("Resource/Movie/$n.m2d" "Resource/Movie/$n.m2h"); done
for f in "$data"/Sound/MS2Sound*.fsb "$data"/Sound/MS2Sound*.fev; do [ -f "$f" ] && list+=("Sound/${f##*/}"); done
list+=(Xml.m2d Xml.m2h)

missing=; todo=(); need=0
size() { wc -c < "$1" | tr -d ' '; }
for f in "${list[@]}"; do
    [ -f "$data/$f" ] || { missing="$missing $f"; continue; }
    s=$(size "$data/$f")
    [ "$(on "stat -c %s '$files/$to/$f' 2>/dev/null")" = "$s" ] || { todo+=("$f"); need=$((need + s)); }
done
[ -z "$missing" ] || die "Not in $data:$missing"
readable() { on "chmod -R a+rX $files/$to" > /dev/null 2>&1; }
[ ${#todo[@]} -gt 0 ] || { readable; echo "Every file is on the phone already."; exit 0; }
free=$(on "df -k $files" | awk 'END { print $4 }')
need_mb=$((need / 1000000 + 1)); free_mb=$((free / 1000 * 1024 / 1000))
echo "${#todo[@]} of ${#list[@]} files to copy, $need_mb MB; $free_mb MB are free on the phone. Its first start needs 1700 MB more."
[ $free_mb -gt $((need_mb + 200)) ] || die "Not enough room on the phone.$([ $films = 0 ] || echo ' Without the films (--no-films) it takes less.')"

n=0
for f in "${todo[@]}"; do
    n=$((n + 1)); echo "$n of ${#todo[@]}: $f"
    on "mkdir -p '$files/$to/$(dirname "$f")'"
    "$adb" push "$data/$f" "$files/$to/$f" < /dev/null || die "The copy ended early. Start this again: it goes on with this file."
    [ "$(on "stat -c %s '$files/$to/$f' 2>/dev/null")" = "$(size "$data/$f")" ] || die "$f did not come over whole. Start this again."
done
readable
echo "Done. On the phone press Start the game."
