#!/bin/sh
# installs muster for the current user, no root needed:
#   curl -fsSL https://raw.githubusercontent.com/codywilliamson/muster/main/install.sh | sh
# env: MUSTER_INSTALL_DIR, MUSTER_VERSION (e.g. 1.6.1), MUSTER_FORCE=1 (reinstall)
set -eu

REPO="codywilliamson/muster"
RELEASES_PAGE="https://github.com/$REPO/releases"

fail() {
    echo "muster install: $*" >&2
    exit 1
}

main() {
    case "$(uname -s)-$(uname -m)" in
        Linux-x86_64) rid="linux-x64" ;;
        Darwin-arm64) rid="osx-arm64" ;;
        *) fail "no build for $(uname -s) $(uname -m) (linux x64 and macOS arm64 only). Releases: $RELEASES_PAGE" ;;
    esac

    link=""
    if [ -n "${MUSTER_INSTALL_DIR:-}" ]; then
        install_dir="$MUSTER_INSTALL_DIR"
    else
        install_dir="$HOME/.local/share/muster"
        link="$HOME/.local/bin/muster"
    fi

    if [ -e "$install_dir/muster" ] && [ -z "${MUSTER_FORCE:-}" ]; then
        fail "muster is already installed at $install_dir. Run 'muster update' to upgrade, or set MUSTER_FORCE=1 to reinstall."
    fi

    if [ -n "${MUSTER_VERSION:-}" ]; then
        version="${MUSTER_VERSION#v}"
    else
        echo "looking up the latest release"
        tag="$(curl -fsSL -H 'Accept: application/vnd.github+json' "https://api.github.com/repos/$REPO/releases/latest" |
            sed -n 's/.*"tag_name"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' | head -n 1)"
        [ -n "$tag" ] || fail "could not read the latest release tag. Releases: $RELEASES_PAGE"
        version="${tag#v}"
    fi

    name="muster-$version-$rid.tar.gz"
    base="https://github.com/$REPO/releases/download/v$version"

    work="$(mktemp -d)"
    trap 'rm -rf "$work"' EXIT INT TERM

    echo "downloading $name"
    curl -fsSL -o "$work/$name" "$base/$name" || fail "could not download $base/$name. Releases: $RELEASES_PAGE"
    curl -fsSL -o "$work/$name.sha256" "$base/$name.sha256" || fail "could not download the .sha256 file"

    expected="$(awk '{print tolower($1); exit}' "$work/$name.sha256")"
    case "$expected" in
        *[!0-9a-f]* | "") fail "the .sha256 file is malformed, nothing was installed" ;;
    esac
    [ "${#expected}" -eq 64 ] || fail "the .sha256 file is malformed, nothing was installed"
    if command -v sha256sum >/dev/null 2>&1; then
        actual="$(sha256sum "$work/$name" | awk '{print $1}')"
    else
        actual="$(shasum -a 256 "$work/$name" | awk '{print $1}')"
    fi
    [ "$actual" = "$expected" ] || fail "sha256 mismatch (expected $expected, got $actual), nothing was installed"
    echo "sha256 ok"

    mkdir "$work/x"
    tar -xzf "$work/$name" -C "$work/x"
    payload="$work/x/muster-$version-$rid"
    [ -f "$payload/muster" ] || fail "the archive has no muster binary, nothing was installed"

    mkdir -p "$install_dir"
    cp -f "$payload"/* "$install_dir"/
    chmod +x "$install_dir/muster"
    echo "installed muster $version to $install_dir"

    if [ -n "$link" ]; then
        mkdir -p "$(dirname "$link")"
        ln -sf "$install_dir/muster" "$link"
        echo "linked $link"
        case ":$PATH:" in
            *":$(dirname "$link"):"*) ;;
            *) echo "add it to your PATH: export PATH=\"$(dirname "$link"):\$PATH\"  (put that in your shell rc file)" ;;
        esac
    fi

    "$install_dir/muster" --version
    echo "next: muster, or muster update later to upgrade"
}

main
