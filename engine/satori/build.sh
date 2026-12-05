#!/bin/bash
# Builds the Satori GC runtime files the exports ship (docs/satori-gc.md): libcoreclr, libclrjit,
# System.Private.CoreLib.dll, libmscordaccore and libmscordbi for linux-x64 (the .dll ones for win-x64), from the
# Satori 10.0 branch merged with the .NET runtime servicing tag the project uses. The merge commit is made here with a
# fixed author and date, so the same pins give the same commit and the same tree on every machine.
#
#   engine/satori/build.sh <work dir> [source|linux|windows|install|package]   (default: source, linux, install)
#
#   source   fetch both pinned commits into <work dir>/runtime and check out the merge
#   linux    build linux-x64 in the .NET cross build image (needs docker; the result needs glibc 2.27, as stock .NET 10)
#   windows  build win-x64 (run on Windows from Git Bash, with Visual Studio 2022 and the C++ workload)
#   install  copy the built files to <work dir>/out/<rid>, write SHA256SUMS, and check them against satori.props
#   package  the release files engine/satori/fetch.sh and CI download, from <work dir>/out (both rids, every file
#            matching its pin) and the runtime's LICENSE.TXT and THIRD-PARTY-NOTICES.TXT from the source:
#            <work dir>/release/satori-<version>-linux-x64.tar.gz, ...-win-x64.zip and SHA256SUMS,
#            for the release tagged satori-<version>. The archives are byte-for-byte the same on every run.
#
# Environment:
#   SATORI_INSTALL_DIR  also copy the files to $SATORI_INSTALL_DIR/<rid> (the export picks them up from
#                       ~/.local/share/MS2Godot/satori/<version>/<rid> by default, see game/MS2Godot.csproj)
#   SATORI_DOCKER_ARGS  linux: extra docker run options (--memory=12g --cpus=8)
#   SATORI_NATIVE=1     linux: build on this machine instead of the cross image (the result then needs this machine's
#                       glibc; OPENSSL_INCLUDE_DIR names OpenSSL 3 headers when the system has OpenSSL 4)
#
# Fetching the full runtime history with blobs is slow; the source step fetches commits and trees only, unpacks the
# Satori commit from the GitHub tarball and lets git fetch just the blobs the merge changes.
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
work=${1:?usage: engine/satori/build.sh <work dir> [source|linux|windows|install|package]}
step=${2:-}

satori_repo=https://github.com/VSadov/Satori.git
satori_commit=8404655e49c3c52b89b9ab4f1d723e43da85f2a6      # branch 10.0-based (runtime 10.0.12 + Satori)
runtime_repo=https://github.com/dotnet/runtime.git
runtime_commit=6aa72daa24f66c01c3d7b6a32519e9d21396deec     # tag v10.0.14 (shipped from dotnet/dotnet 0427b9ab)
merge_tree=87569a992e1cc08020b3cd6bd9cff151d90d0e9f
merge_commit=579afece5463d75d0e17804c61246f7ace2c9c1d       # made below from the two pins and a fixed date
patch_version=14                                            # the runtime repo's Versions.props still says 13
# the tag moves; the digest is the image the pinned hashes in satori.props were built with
cross_image=mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net10.0-cross-amd64@sha256:c919cc2b6229e52951407e404c7e371473ae0f99214641b0e9312c950dadf4d6
subset=clr.runtime+clr.jit+clr.corelib+clr.nativecorelib
version=$(sed -n 's:.*<Ms2SatoriVersion>\(.*\)</Ms2SatoriVersion>.*:\1:p' "$here/satori.props")

mkdir -p "$work"
work=$(cd "$work" && pwd)
src="$work/runtime"
id=(-c user.name=build -c user.email=build@localhost -c commit.gpgsign=false)

source_step() {
    if [ ! -d "$src/.git" ]; then
        git init -q "$src"
        git -C "$src" remote add satori "$satori_repo"
        git -C "$src" remote add runtime "$runtime_repo"
        git -C "$src" config remote.satori.promisor true
        git -C "$src" config remote.satori.partialclonefilter blob:none
        git -C "$src" config remote.runtime.promisor true
        git -C "$src" config remote.runtime.partialclonefilter blob:none
        git -C "$src" config core.autocrlf false
    fi
    cd "$src"
    # --no-lazy-fetch: a missing commit would otherwise be fetched without negotiation, with all of its history. The
    # skipping negotiator finds the history the two repositories share past Satori's own commits.
    have_commit() { git --no-lazy-fetch cat-file -e "$1^{commit}" 2> /dev/null; }
    have_commit "$satori_commit" || git fetch -q --filter=blob:none satori "$satori_commit"
    have_commit "$runtime_commit" ||
        git -c fetch.negotiationAlgorithm=skipping fetch -q --filter=blob:none runtime "$runtime_commit"
    # Each server sends only the objects its own branches reach, and a lazy fetch asks one server for a mixed list, which
    # both refuse. So fetch each side's changed files from its own server first: the merge needs the files both sides
    # changed, the checkout below the files the runtime side changed. Neither side deletes a file, so no rename search.
    base=$(git merge-base "$satori_commit" "$runtime_commit")
    git diff --no-renames --name-only "$base" "$satori_commit" | LC_ALL=C sort > "$work/satori.files"
    git diff --no-renames --name-only "$base" "$runtime_commit" | LC_ALL=C sort > "$work/runtime.files"
    blobs_of() { # commit, file list: the blob ids not here yet
        xargs -r -d '\n' git ls-tree -r --format='%(objectname)' "$1" -- < "$2" \
            | while read -r o; do git --no-lazy-fetch cat-file -e "$o" 2> /dev/null || echo "$o"; done
    }
    fetch_blobs() { # remote, ids on stdin
        xargs -r git -c fetch.negotiationAlgorithm=noop fetch -q --no-tags --no-write-fetch-head --filter=blob:none "$1"
    }
    LC_ALL=C comm -12 "$work/satori.files" "$work/runtime.files" > "$work/both.files"
    if [ -s "$work/both.files" ]; then
        { blobs_of "$base" "$work/both.files"; blobs_of "$satori_commit" "$work/both.files"; } | fetch_blobs satori
        blobs_of "$runtime_commit" "$work/both.files" | fetch_blobs runtime
    fi
    blobs_of "$runtime_commit" "$work/runtime.files" | fetch_blobs runtime
    tree=$(git merge-tree --write-tree "$satori_commit" "$runtime_commit")
    [ "$tree" = "$merge_tree" ] || { echo "build.sh: merge tree is $tree, expected $merge_tree" >&2; exit 1; }
    commit=$(GIT_AUTHOR_DATE='2026-12-04T00:00:00Z' GIT_COMMITTER_DATE='2026-12-04T00:00:00Z' \
        git "${id[@]}" commit-tree "$tree" -p "$satori_commit" -p "$runtime_commit" \
        -m "Merge runtime v10.0.14 into Satori 10.0-based")
    [ "$commit" = "$merge_commit" ] || { echo "build.sh: merge commit is $commit, expected $merge_commit" >&2; exit 1; }
    if [ "$(git rev-parse -q --verify HEAD || true)" != "$commit" ]; then
        if ! git rev-parse -q --verify HEAD > /dev/null; then
            # First checkout: unpack the Satori commit from the tarball, register it in the index (git hashes the
            # files, no blob download), then move to the merge, which fetches only the blobs that differ.
            if [ ! -e .git/satori-tarball ]; then
                curl -fsSL "https://codeload.github.com/VSadov/Satori/tar.gz/$satori_commit" | tar -xz --strip-components=1
                touch .git/satori-tarball
            fi
            # First refresh with "* -text": with the tree's "* text=auto", git reads the index blob of every file that
            # has a CR to decide on the conversion, which fetches those blobs one by one. The second refresh, with the
            # tree's attributes, matches the eol=crlf files (the tarball has them converted). export-ignore files are
            # not in the tarball: checked out from git.
            git read-tree "$satori_commit"
            echo '* -text' > .git/info/attributes
            git update-index -q --refresh > /dev/null || true
            rm .git/info/attributes
            git update-index -q --refresh > /dev/null || true
            git diff --name-only -z --diff-filter=D | xargs -0r git checkout --
            changed=$(git diff --name-only)
            [ -z "$changed" ] || { echo "build.sh: tarball differs from $satori_commit: $changed" >&2; exit 1; }
            git update-ref HEAD "$satori_commit"
        fi
        git checkout -q -B satori-ms2 "$commit"
    fi
    [ -z "$(git status --porcelain --untracked-files=no)" ] || { echo "build.sh: $src has local changes" >&2; exit 1; }
    echo "source: $commit (tree $tree)"
}

linux_step() {
    cd "$src"
    local args=(-subset "$subset" -c Release -arch x64 -os linux "/p:PatchVersion=$patch_version" /p:NuGetAudit=false)
    if [ "${SATORI_NATIVE:-0}" = 1 ]; then
        ./build.sh "${args[@]}" ${OPENSSL_INCLUDE_DIR:+-cmakeargs "-DOPENSSL_INCLUDE_DIR=$OPENSSL_INCLUDE_DIR"}
    else
        mkdir -p "$work/home"
        # SATORI_DOCKER_ARGS: extra docker run options, e.g. "--memory=12g --cpus=8"
        # shellcheck disable=SC2086
        docker run --rm ${SATORI_DOCKER_ARGS:-} --user "$(id -u):$(id -g)" -e HOME=/work/home -e ROOTFS_DIR=/crossrootfs/x64 \
            -e NUGET_PACKAGES=/work/home/.nuget/packages -v "$work:/work" -w /work/runtime "$cross_image" \
            ./build.sh "${args[@]}" -cross
    fi
}

windows_step() {
    cd "$src"
    case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) ;; *) echo "build.sh: the windows step runs on Windows" >&2; exit 2 ;; esac
    # clr.alljits: a build on an x64 Windows host is not a cross build, so the JIT that crossgen2 loads to precompile
    # CoreLib (clrjit_win_x64_x64.dll) comes from this subset (the Linux cross build makes it with its cross tools)
    cmd //c build.cmd -subset "$subset+clr.alljits" -c Release -arch x64 "/p:PatchVersion=$patch_version" /p:NuGetAudit=false
}

# The files per rid: native runtime, JIT, CoreLib as precompiled by clr.nativecorelib (below artifacts/bin; IL/ holds
# the IL-only CoreLib, which would run every CoreLib method through the JIT), and the data access (DAC) and debugging
# (DBI) libraries that dotnet-dump, createdump and debuggers load to read the runtime's structures: those must come
# from the same build as the runtime (clr.runtime builds them).
files_of() {
    case "$1" in
        linux-x64) echo coreclr/linux.x64.Release/libcoreclr.so coreclr/linux.x64.Release/libclrjit.so \
            coreclr/linux.x64.Release/System.Private.CoreLib.dll \
            coreclr/linux.x64.Release/libmscordaccore.so coreclr/linux.x64.Release/libmscordbi.so ;;
        win-x64) echo coreclr/windows.x64.Release/coreclr.dll coreclr/windows.x64.Release/clrjit.dll \
            coreclr/windows.x64.Release/System.Private.CoreLib.dll \
            coreclr/windows.x64.Release/mscordaccore.dll coreclr/windows.x64.Release/mscordbi.dll ;;
    esac
}

install_step() {
    local rid f found=0
    for rid in linux-x64 win-x64; do
        local have=1
        for f in $(files_of "$rid"); do [ -f "$src/artifacts/bin/$f" ] || have=0; done
        [ "$have" = 1 ] || continue
        found=1
        mkdir -p "$work/out/$rid"
        for f in $(files_of "$rid"); do cp "$src/artifacts/bin/$f" "$work/out/$rid/"; done
        if [ -n "${SATORI_INSTALL_DIR:-}" ]; then
            mkdir -p "$SATORI_INSTALL_DIR/$rid"
            for f in $(files_of "$rid"); do cp "$src/artifacts/bin/$f" "$SATORI_INSTALL_DIR/$rid/"; done
        fi
    done
    [ "$found" = 1 ] || { echo "build.sh: nothing built yet" >&2; exit 1; }
    cd "$work/out"
    find . -type f ! -name SHA256SUMS | sed 's:^\./::' | LC_ALL=C sort | xargs sha256sum > SHA256SUMS
    cat SHA256SUMS
    # satori.props pins one hash per file; a file built here that differs is reported here, and the export then stops
    # unless MS2_SATORI_UNPINNED=1 (the native builds are not bit-for-bit reproducible across toolchains).
    while read -r sum path; do
        pinned=$(sed -n "s:.*Include=\"$(basename "$path")\" Rid=\"$(dirname "$path")\" Sha256=\"\([0-9a-f]*\)\".*:\1:p" \
            "$here/satori.props")
        if [ "$pinned" = "$sum" ]; then echo "pinned: $path"
        else echo "build.sh: $path is $sum, satori.props pins ${pinned:-nothing}" >&2; fi
    done < SHA256SUMS
    echo "version $version"
}

package_step() {
    local rid name pin
    cd "$work/out"
    for rid in linux-x64 win-x64; do
        while read -r name pin; do
            [ -f "$rid/$name" ] && [ "$(sha256sum "$rid/$name" | cut -d' ' -f1)" = "$pin" ] ||
                { echo "build.sh: package: $rid/$name is missing or differs from satori.props" >&2; exit 1; }
        done < <(sed -n "s:.*Include=\"\([^\"]*\)\" Rid=\"$rid\" Sha256=\"\([0-9a-f]*\)\".*:\1 \2:p" "$here/satori.props")
    done
    # the runtime's license and third-party notices go with its binaries (MIT: the notice comes with every copy)
    for name in LICENSE.TXT THIRD-PARTY-NOTICES.TXT; do
        [ -f "$src/$name" ] || { echo "build.sh: package: $src/$name is missing (run the source step)" >&2; exit 1; }
    done
    mkdir -p "$work/release"
    # the pinned files and the notices, sorted, with a fixed date, owner and mode: the same bytes on every run
    python3 -I - "$here/satori.props" "$work/out" "$work/release" "$version" "$src" <<'PY'
import gzip, hashlib, io, re, sys, tarfile, zipfile
props, out, rel, version, src = sys.argv[1:]
pins = re.findall(r'Include="([^"]+)" Rid="([^"]+)" Sha256="([0-9a-f]+)"', open(props).read())
notices = {n: open(f"{src}/{n}", "rb").read() for n in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT")}
sums = []
for rid in ("linux-x64", "win-x64"):
    names = sorted([n for n, r, _ in pins if r == rid] + list(notices))
    blobs = {n: notices[n] if n in notices else open(f"{out}/{rid}/{n}", "rb").read() for n in names}
    sums += [(hashlib.sha256(blobs[n]).hexdigest(), f"{rid}/{n}") for n in names]
    if rid.startswith("win-"):
        with zipfile.ZipFile(f"{rel}/satori-{version}-{rid}.zip", "w") as z:
            for n in names:
                i = zipfile.ZipInfo(f"{rid}/{n}", (2026, 1, 1, 0, 0, 0))
                i.compress_type, i.external_attr = zipfile.ZIP_DEFLATED, 0o644 << 16
                z.writestr(i, blobs[n], compresslevel=9)
    else:
        raw = io.BytesIO()
        with tarfile.open(fileobj=raw, mode="w", format=tarfile.USTAR_FORMAT) as t:
            for n in names:
                i = tarfile.TarInfo(f"{rid}/{n}")
                i.size, i.mtime, i.mode, i.uid, i.gid, i.uname, i.gname = len(blobs[n]), 1767225600, 0o644 if n in notices else 0o755, 0, 0, "", ""
                t.addfile(i, io.BytesIO(blobs[n]))
        with open(f"{rel}/satori-{version}-{rid}.tar.gz", "wb") as f:
            with gzip.GzipFile(fileobj=f, mode="wb", mtime=0, filename="") as g:
                g.write(raw.getvalue())
with open(f"{rel}/SHA256SUMS", "w", newline="\n") as f:
    f.writelines(f"{h}  {p}\n" for h, p in sums)
PY
    cd "$work/release"
    ls -l
    echo "release tag satori-$version: upload the files above"
}

case "$step" in
    '') source_step; linux_step; install_step ;;
    source) source_step ;;
    linux) linux_step ;;
    windows) windows_step ;;
    install) install_step ;;
    package) package_step ;;
    *) echo "build.sh: unknown step $step" >&2; exit 2 ;;
esac
