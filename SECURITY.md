# Security policy

## Reporting a vulnerability

Please do not open a public issue. Use GitHub private vulnerability reporting instead:

https://github.com/codywilliamson/muster/security/advisories/new

Include the version (`muster --version`), your OS, and the exact command that shows the problem. You should get a first reply within a few days. Fixes ship in a patch release and the advisory credits you unless you ask otherwise.

Only the latest release gets security fixes.

## Verifying a download

Release archives carry build provenance (a signed GitHub attestation) and a `.sha256` file next to each one. Check both before you run a binary you downloaded:

```sh
sha256sum -c muster-<version>-linux-x64.tar.gz.sha256
gh attestation verify muster-<version>-linux-x64.tar.gz --repo codywilliamson/muster
```

On macOS use `shasum -a 256 -c` instead of `sha256sum -c`. `gh attestation verify` proves the archive was built by this repo's `publish` workflow from a tagged commit. A mismatch on either check means do not run it, and please report it.

## How the repo defends itself

- Workflows run with read-only tokens and elevate per job.
- Every GitHub Action is pinned to a full commit SHA. Dependabot proposes updates.
- CodeQL, dependency review and OpenSSF Scorecard run on GitHub Actions.
- Secret scanning, push protection and Dependabot alerts are on. `dotnet run eng/github-setup.cs` sets them up.
