#!/bin/bash
# Signs, notarizes and packages a Build Game .app for players outside the Mac App Store (itch.io, a website).
# Given an x64 and an Apple Silicon build of the same game, it merges them into one universal app.
#
# Usage: sign-game.sh [options] <Game.app> [<Game.app for the other architecture>]
#   --profile <name>    notarytool keychain profile, made once with `xcrun notarytool store-credentials <name>`
#   --identity <name>   signing identity; by default the only "Developer ID Application" one in the keychain
#   --out <folder>      where the results go; by default mac-signed beside the build's osx-* folder
#   --no-notarize       stop after signing, to test the script; players' Macs will refuse the result
#
# Leaves <Game>.app (push it with butler) and <Game>-mac-<arch>.zip (upload it in a browser). The builds passed in
# are only read. No password is taken here: the notary login stays in the keychain.
set -euo pipefail

fail() { echo "sign-game: $*" >&2; exit 1; }
step() { echo "==> $*"; }

profile=""; identity=""; out=""; notarize=1; apps=()
while [[ $# -gt 0 ]]; do
    case $1 in
        --profile|--identity|--out) [[ $# -ge 2 ]] || fail "$1 needs a value"; printf -v "${1#--}" '%s' "$2"; shift 2 ;;
        --no-notarize) notarize=0; shift ;;
        -*) fail "unknown option $1" ;;
        *) apps+=("${1%/}"); shift ;;
    esac
done
[[ ${#apps[@]} -eq 1 || ${#apps[@]} -eq 2 ]] || fail "pass one or two .app bundles"
[[ $notarize -eq 0 || -n $profile ]] || fail "--profile is needed to notarize (or pass --no-notarize)"

plist_value() { /usr/libexec/PlistBuddy -c "Print :$2" "$1/Contents/Info.plist"; }
# Every executable and library in a bundle, one path per line; universal files also list each slice, which is dropped.
machos() { find "$1" -type f -print0 | xargs -0 file --no-pad | grep -v ' (for architecture ' | sed -n 's/: Mach-O .*//p'; }

for app in "${apps[@]}"; do
    [[ -f $app/Contents/Info.plist ]] || fail "$app is not an app bundle"
    # Managed builds need JIT entitlements and ship unsigned .dll files, which this script does not handle.
    [[ -z $(find "$app/Contents" -name '*.dll' -print -quit) ]] || fail "$app is not a Native AOT build"
done
exe=$(plist_value "${apps[0]}" CFBundleExecutable)
name=$(basename "${apps[0]}" .app)
[[ -n $out ]] || out="$(cd "$(dirname "${apps[0]}")/.." && pwd)/mac-signed"

if [[ -z $identity ]]; then
    found=$(security find-identity -v -p codesigning | sed -n 's/.*"\(Developer ID Application: .*\)"/\1/p' | sort -u)
    [[ -n $found ]] || fail "no Developer ID Application certificate in the keychain (Xcode > Settings > Accounts > Manage Certificates)"
    [[ $(wc -l <<<"$found") -eq 1 ]] || fail "several Developer ID certificates, pick one with --identity:"$'\n'"$found"
    identity=$found
fi

work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
app="$work/$name.app"
ditto "${apps[0]}" "$app"

if [[ ${#apps[@]} -eq 2 ]]; then
    step "Merging $(lipo -archs "${apps[0]}/Contents/MacOS/$exe") and $(lipo -archs "${apps[1]}/Contents/MacOS/$exe")"
    other="$work/other.app"
    ditto "${apps[1]}" "$other"
    while IFS= read -r file; do
        rel=${file#"$app/"}
        [[ -f $other/$rel ]] || fail "$rel is missing from ${apps[1]}"
        for arch in $(lipo -archs "$other/$rel"); do
            [[ " $(lipo -archs "$file") " == *" $arch "* ]] && continue
            lipo "$other/$rel" -thin "$arch" -output "$work/slice" 2>/dev/null || cp "$other/$rel" "$work/slice"
            lipo -create "$file" "$work/slice" -output "$work/merged"
            cat "$work/merged" > "$file"
        done
        cat "$file" > "$other/$rel"
    done < <(machos "$app")
    # Both halves now share one set of game files, so any difference means the builds came from different content.
    differences=$(diff -rq -x _CodeSignature "$app" "$other" || true)
    [[ -z $differences ]] || fail "the two builds differ; build both from the same project state:"$'\n'"${differences//$work\//}"
    rm -rf -- "$other"
fi

archs=$(lipo -archs "$app/Contents/MacOS/$exe")
label=${archs// /-}
[[ $archs == *x86_64* && $archs == *arm64* ]] && label=universal

# Inside-out: libraries first, then the bundle, which seals them. Native AOT needs no entitlements, and libraries
# signed by the same team load under the hardened runtime without turning library validation off.
step "Signing $name.app ($label) as $identity"
rm -rf -- "$app/Contents/_CodeSignature"
xattr -cr "$app"
while IFS= read -r file; do
    [[ $file != "$app/Contents/MacOS/$exe" ]] || continue
    for arch in $archs; do
        [[ " $(lipo -archs "$file") " == *" $arch "* ]] || fail "${file#"$app/"} has no $arch code"
    done
    codesign --force --timestamp --options runtime --sign "$identity" "$file"
done < <(machos "$app")
codesign --force --timestamp --options runtime --sign "$identity" "$app"
codesign --verify --strict --deep --verbose=1 "$app"

if [[ $notarize -eq 1 ]]; then
    step "Notarizing with Apple (usually a few minutes)"
    ditto -c -k --keepParent "$app" "$work/submit.zip"
    xcrun notarytool submit "$work/submit.zip" --keychain-profile "$profile" --wait --timeout 1h \
        --output-format json > "$work/result.json" || { cat "$work/result.json" >&2; fail "notarytool could not submit the app"; }
    status=$(plutil -extract status raw "$work/result.json")
    if [[ $status != Accepted ]]; then
        xcrun notarytool log "$(plutil -extract id raw "$work/result.json")" --keychain-profile "$profile" >&2 || true
        fail "Apple answered $status"
    fi
    # The ticket goes inside the bundle, so it survives zipping and butler and works on Macs that are offline.
    xcrun stapler staple -q "$app"
    xcrun stapler validate -q "$app"
    # Gatekeeper reuses a lookup made before Apple published the ticket for up to five minutes, so a first no can be stale.
    for attempt in {1..12}; do
        spctl --assess --type execute --verbose=2 "$app" && break
        [[ $attempt -lt 12 ]] || fail "Apple accepted the app but Gatekeeper on this Mac still refuses it"
        sleep 30
    done
fi

step "Packaging"
zip="$name-mac-$label.zip"
ditto -c -k --keepParent "$app" "$work/$zip"
# A zip that loses a permission or a symlink breaks the signature, so check what players will unpack.
mkdir "$work/unzipped"
ditto -x -k "$work/$zip" "$work/unzipped"
codesign --verify --strict --deep "$work/unzipped/$name.app"
[[ $notarize -eq 0 ]] || spctl --assess --type execute "$work/unzipped/$name.app"

mkdir -p "$out"
rm -rf -- "${out:?}/$name.app" "${out:?}/$zip"
mv "$app" "$out/$name.app"
mv "$work/$zip" "$out/$zip"
[[ $notarize -eq 1 ]] && echo "Ready for players:" || echo "Signed but NOT notarized, for testing only:"
echo "  $out/$name.app"
echo "  $out/$zip"
