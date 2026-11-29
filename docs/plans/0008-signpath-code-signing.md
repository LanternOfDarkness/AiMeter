# Free code signing through SignPath Foundation — plan

**Date:** 2026-11-20
**Status:** Planned, not started. Nothing below is implemented.
**Goal:** release `AiMeter.exe` with an Authenticode signature from SignPath Foundation's free
open-source program, so Windows SmartScreen builds trust across versions instead of
resetting with every release.

## Background

- AiMeter ships as a single framework-dependent `AiMeter.exe`, built and uploaded by hand
  (`docs/releasing.md`). It is unsigned, so SmartScreen warns on each new version.
- SignPath Foundation signs open-source projects for free. Their conditions
  (https://signpath.org/terms) require, in short:
  - OSI license, no closed-source components (MIT; WebView2 counts as an allowed upstream
    component);
  - an actively maintained, already released project whose features are described on the
    download page;
  - **binaries built automatically from the public repo**, verified by SignPath, with a
    **manual approval for each release**;
  - **MFA** for every team member on GitHub and SignPath;
  - a **"Code signing policy"** on the home and download pages, with the line
    *"Free code signing provided by SignPath.io, certificate by SignPath Foundation"* and the
    team roles (authors, reviewers, approvers);
  - a privacy policy covering every automatic network connection, with a way to turn those
    off;
  - consistent product name and version metadata in every signed binary.
- **Trade-offs accepted:** the publisher Windows shows is "SignPath Foundation", not VeLab;
  each release waits for a manual approval in SignPath; acceptance is discretionary, has no
  published timeline and can be revoked.

## Current fit

| Requirement | Status | Work |
|---|---|---|
| License, no closed parts | Met | None |
| Released and documented | Met (README, website) | None |
| Privacy policy | Met: covers claude.ai, opencode.ai, GitHub update checks | Small: make it reachable from the app (step 4) |
| Automatic transfers can be turned off | Met: update checks toggle in Settings | None |
| Built in CI from the public repo | **Missing**: no `.github/` folder | Step 2 |
| Code signing policy page | **Missing** | Step 3 |
| MFA | Unknown | Step 1 (owner) |
| Roles: authors, reviewers, approvers | Single maintainer holds all | State it in the policy; expect a question |
| Product name/version metadata | Met: `<Product>AiMeter</Product>`, `<Version>` in `AiMeter.csproj` | Enforce in the SignPath artifact configuration |

## Updater interaction (must not break)

- `GithubReleaseFeed` takes the SHA-256 from GitHub's asset `digest` first and falls back to
  the `AiMeter.exe.sha256` asset (`src/AiMeter/Services/Updates/GithubReleaseFeed.cs`).
  `UpdateDownloader` then checks the hash and the embedded `ProductVersion`.
- Signing changes the file's bytes. So:
  - only the **signed** exe may be uploaded to the release (GitHub then computes the right
    digest itself);
  - `AiMeter.exe.sha256` and the hash in the README and release notes must be computed
    **from the signed file**, never from the build output;
  - the signed file's `ProductVersion` must still equal the tag (signing doesn't touch
    version resources, but the workflow checks it anyway).
- No app code change is needed for signed updates. Optional later hardening (not in this
  plan): have the updater require a valid Authenticode signature once all releases are
  signed.

## Steps

### 1. Owner prerequisites (manual, VeLab)

1. Turn on two-factor authentication on the GitHub account that owns the repo.
2. Read the current terms at https://signpath.org/terms and the form at
   https://signpath.org/apply. Both may have changed since this plan was written.
3. Don't apply yet: apply after steps 2–3 are merged, so reviewers see a CI build and a
   published policy.

### 2. GitHub Actions release workflow

New file `.github/workflows/release.yml`, triggered by pushing a `v*` tag (plus
`workflow_dispatch` for dry runs).

Job `build` on `windows-latest`:

1. Check out the tagged commit.
2. `actions/setup-dotnet` with the .NET 10 SDK. Add a `global.json` that pins the SDK used
   locally (10.0.401), so CI and local builds match.
3. Fail if the tag (without `v`) differs from `<Version>` in `src/AiMeter/AiMeter.csproj`.
4. `dotnet test` (WPF tests need the Windows runner).
5. Publish exactly as `docs/releasing.md` does, adding `-p:ContinuousIntegrationBuild=true`
   for a deterministic build:
   `dotnet publish src/AiMeter/AiMeter.csproj -c Release -r win-x64 --self-contained false
   -p:PublishSingleFile=true -p:ContinuousIntegrationBuild=true -o publish/win-x64`
6. Fail unless the output folder contains only `AiMeter.exe`, whose `ProductVersion` starts
   with the tag version.
7. `actions/upload-artifact` the folder as `AiMeter-unsigned`; keep its artifact id as a job
   output.

Job `sign` (needs `build`; runs only when the SignPath secrets exist, so the workflow
works before acceptance):

1. Use SignPath's GitHub action (`signpath/github-action-submit-signing-request`; check the
   current version and inputs in SignPath's docs). Pass the API token, organization id,
   project slug, signing policy slug (`test-signing` until approved, then
   `release-signing`), artifact configuration slug and the unsigned artifact id.
   Set `wait-for-completion` and an output directory. The run waits here until the
   maintainer approves the request in SignPath.
2. Verify the result: `Get-AuthenticodeSignature AiMeter.exe` must report `Valid`, with the
   SignPath Foundation certificate.

Job `release` (needs `sign`, or `build` when signing is skipped):

1. Compute SHA-256 of the final exe (signed when available) and write
   `AiMeter.exe.sha256` (`<64 lowercase hex>  AiMeter.exe`).
2. Create a **draft** GitHub release for the tag with both files, using the CHANGELOG
   section for that version as the body, plus the hash and the code signing line.
   Publishing the draft stays a manual step: the updater ignores drafts, so nothing reaches
   users until the maintainer reviews and publishes it.

Secrets and variables (added by the owner after acceptance): `SIGNPATH_API_TOKEN` (secret),
`SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_SIGNING_POLICY_SLUG`,
`SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` (variables). Workflow permissions: `contents: write`
for the release, `actions: read` for the artifact.

SignPath side (configured in their web UI after acceptance; record it in
`docs/releasing.md`):

- Trusted build system: GitHub.com, linked to `LanternOfDarkness/AiMeter`.
- Artifact configuration: a zip containing one PE file `AiMeter.exe` to Authenticode-sign,
  with product name `AiMeter` and product version restricted to match the release.
- Approver: the maintainer.

### 3. Code signing policy page and disclosures

1. New `docs/code-signing.md` (Jekyll page, `permalink: /code-signing/`) containing:
   - *"Free code signing provided by [SignPath.io](https://signpath.io), certificate by
     [SignPath Foundation](https://signpath.org)"*;
   - roles: committers and approvers = the maintainer (link the GitHub profile);
     reviewers = the maintainer reviews every external pull request;
   - what is signed (only `AiMeter.exe` built by the release workflow from this repo) and that
     each release is approved by hand;
   - a link to the privacy policy.
2. Link it from the website footer and download area (`docs/index.html`), the README
   Download section, and every release's notes.
3. Update the README and website SmartScreen text: once releases are signed, explain that
   the publisher is SignPath Foundation, and that the warning fades as the certificate gains
   reputation.

### 4. Privacy policy reachable from the app

The terms ask that the policy for automatic transfers be shown "during installation". The
portable exe has no installation step, so:

- add a **Privacy policy** link next to the update-check toggle in Settings → General →
  Updates, opening https://lanternofdarkness.github.io/AiMeter/privacy/;
- add the same link to the installer's finish page if the installer is ever published.

### 5. Apply to SignPath Foundation (manual, owner)

Apply at https://signpath.org/apply with: repo URL, website, privacy policy and
code-signing policy URLs, the workflow file, and a note that the project has one
maintainer who holds all roles and reviews all external contributions.

The form also asks for these fields (read from the form on 2026-11-25):

- **Download URL**: a page where users download the software, and which must say that the
  project uses SignPath Foundation for code signing. Use the website,
  https://lanternofdarkness.github.io/AiMeter/. Its download area must carry the code
  signing line and the "Code signing policy" link (step 3.2) before applying. The README
  Download section gets the same line.
- **Tagline** (required, one sentence, may appear on the SignPath Foundation website).
  Draft: *"A small Windows tray widget that keeps your AI usage limits and reset times in
  view."*
- **Description** (required, one short paragraph, no version-specific features or
  dependencies). Draft:
  *"AiMeter is an open-source Windows app for people who work with AI coding assistants
  on subscription plans. It shows how much of each usage limit is left and when it resets,
  in a small always-on-top widget or inside the taskbar, so users can pace their work
  instead of running into a limit unexpectedly. It runs locally, talks only to the
  services the user signs in to, and keeps itself up to date from GitHub releases."*
- **Reputation** (required: links or information showing the project is widely used or
  trusted, such as media coverage, blog posts, download statistics, GitHub insights or
  community discussions). Current numbers (2026-11-25): 2 stars, 0 forks, about 31 release
  downloads across 9 releases since July 2026. This is the weakest part of the
  application. Before applying, collect what exists and build more:
  - launch plan, channel rules and copy-paste post drafts:
    `docs/plans/0012-reputation-posts.md`;
  - release download totals and the repo's traffic graph (GitHub Insights → Traffic);
  - posts or threads about AiMeter (Reddit, Hacker News, Claude/OpenCode community
    channels, a blog post or write-up);
  - the release history and changelog as evidence of active maintenance.

### 6. First signed release

1. After acceptance: configure the SignPath project (step 2), add the secrets, and run the
   workflow on a test tag with the `test-signing` policy.
2. Switch to `release-signing`, then release the next version (v2.1.1 or later) through the
   pipeline: approve in SignPath, review the draft, publish.
3. Verify on a clean machine or VM:
   - `Get-AuthenticodeSignature` reports `Valid`, signer SignPath Foundation;
   - File Properties → Digital Signatures lists it;
   - an existing v2.1.0 install updates itself to the signed build (digest and version
     checks pass).
4. Rewrite `docs/releasing.md` around the workflow, keeping the manual steps as a fallback.

## Phasing

- **Before acceptance:** steps 2 (with signing skipped), 3 and 4 can ship. The workflow then
  produces unsigned draft releases, which also shows SignPath a verifiable CI build.
- **After acceptance:** steps 5 and 6.

## Out of scope

- Signing the Inno Setup installer (not published).
- Requiring a valid signature in the updater.
- winget publication.

## Risks

- **Rejection or a long review.** The unsigned CI pipeline is still worth having.
- **Low reputation.** The form requires evidence of wide use or trust, and the project has
  few stars and downloads so far. Applying too early risks a rejection. Wait until there is
  public discussion or growing download numbers to point to.
- **Single maintainer.** SignPath may ask how reviews and approvals are separated. Answer:
  every external change goes through a reviewed pull request, and every signing request is
  approved by hand.
- **Approval delays releases.** The workflow waits for the SignPath approval. If it times
  out, re-run the `sign` job.
- **Hash taken before signing.** This would make every client reject the update. Step 2
  computes the hash only in the `release` job, from the final file.
- **Revocation.** If SignPath revokes the certificate, fall back to unsigned releases
  (`docs/releasing.md` manual steps) while it is resolved.
