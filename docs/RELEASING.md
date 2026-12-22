# Releasing GridForge

## Validate the candidate

1. Add a versioned entry to the [migration guide](MIGRATION.md) covering API
   changes, dependency updates, adapter rebuilds, and saved data.
2. Verify that the upstream packages are available on NuGet. Update runtime,
   test, and benchmark references, including source-mode package references with
   excluded compile and runtime assets. Inspect the restored graphs and packed
   dependency groups for both target frameworks and profiles.
3. Update the immutable upstream release commits in
   [build-and-test](../.github/workflows/build-and-test.yml). Validate both
   profiles against sibling checkouts at those revisions. Pass
   `UseLocalLsfStack=true` and `DisableTransitiveProjectReferences=true`
   globally, use `-m:1` through restore, build, and test, and pass
   `-p:BuildInParallel=false` at build time.
4. Validate both package profiles with `UseLocalLsfStack=false` and
   `DisableTransitiveProjectReferences=false` using published dependencies. Run
   the [raw coverage gate](../CONTRIBUTING.md#coverage-validation) for both
   modes and profiles.
5. Open both packages and check their respective README install commands, icons,
   licenses, dependency groups, and DLL/XML pairs for `netstandard2.1` and
   `net10.0`. Validate a matched DLL set for adapters that bundle binaries.
   Exercise representative old save data when persistence changes.

## Assemble Pages

CI runs the raw Cobertura gate before ReportGenerator builds the report. To
review the Pages artifact locally, start with a fresh Standard Release
package-mode build and coverage run. Run these commands from the repository root
with Python 3 and ReportGenerator available. Use fresh output folders.

```powershell
dotnet build src/GridForge/GridForge.csproj --configuration Release -p:UseLocalLsfStack=false -p:CopyLocalLockFileAssemblies=true
dotnet tool restore
dotnet tool run docfx docs/site/docfx.json --warningsAsErrors
reportgenerator "-reports:artifacts/coverage/Release/**/coverage.cobertura.xml" "-targetdir:artifacts/coverage-report" "-reporttypes:Html;MarkdownSummaryGithub;Badges;JsonSummary" "-filefilters:-**/MemoryPack.Generator/**;-**/*.g.cs;-**/obj/**"
New-Item -ItemType Directory -Force artifacts/pages/coverage | Out-Null
Copy-Item docs/site/obj/_site/* artifacts/pages -Recurse
Copy-Item artifacts/coverage-report/* artifacts/pages/coverage -Recurse
python .assets/scripts/check-pages.py artifacts/pages docs/site/guides
```

Before changing routing, capture the live guide, API, and coverage entry points
and anchors. Compare them with the assembled artifact. The site source lives in
`docs/site` and publishes `guides/` and `api/`. Coverage publishes under
`coverage/`. Generated coverage source anchors can move with the code.

## Build the release ZIPs

Run [set-version-and-build.ps1](../.assets/scripts/set-version-and-build.ps1)
from the reviewed `main` checkout with GitVersion.Tool installed. GitVersion can
report different versions for the same commit on `develop` and `main`. Check
`MajorMinorPatch` against the migration heading and planned tag.

```powershell
dotnet-gitversion -output json -nofetch
./.assets/scripts/set-version-and-build.ps1 -OutputDirectory artifacts/candidate
```

Use a fresh destination for each candidate. Relative paths start at the
repository root. The default is `artifacts/releases`. The helper replaces only
the four matching ZIPs, so older versions and retired frameworks can remain in a
reused destination.

The helper uses published dependencies even in a source-mode shell. It builds
each profile in isolation and verifies assembly versions, XML documentation,
dependency pins and MemoryPack selection before copying any ZIPs. Attach only
the `netstandard2.1` and `net10.0` archives for `Release` and `ReleaseLean`.
Ordinary `bin` and `obj` outputs stay untouched. For NuGet inspection, use the
package builds from candidate validation. The ZIP helper skips NuGet packing.

## Package and publish

- Promote the validated code to `main`. A successful main push through
  `build-and-test` triggers
  [Pages publishing](../.github/workflows/coverage.yml). Verify the deployed
  site after the run.
- Publish a GitHub release for the approved `vMAJOR.MINOR.PATCH` tag.
  [publish-nuget](../.github/workflows/publish-nuget.yml) checks the tag against
  GitVersion, builds and tests both profiles, and verifies the two `.nupkg` and
  two `.snupkg` files. It uploads those files, pushes the NuGet packages via
  trusted publishing, and announces the release to Discord after publishing.
- Verify that both package IDs and versions appear on NuGet and that their
  README files and dependency groups match the candidates.
