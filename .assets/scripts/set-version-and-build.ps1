# Build the four release ZIPs without touching the caller's development outputs.
param([string]$OutputDirectory = 'artifacts/releases')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-ReleaseOutput {
    param($Directory, $Version, [xml]$Project, [bool]$Lean)

    $dll = Get-Item -LiteralPath (Join-Path $Directory 'GridForge.dll')
    $assembly = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName)
    if ($assembly.Name -ne 'GridForge' -or $assembly.Version.ToString() -ne $Version.AssemblySemVer -or
        $dll.VersionInfo.FileVersion -ne $Version.AssemblySemFileVer -or
        !(Test-Path -LiteralPath (Join-Path $Directory 'GridForge.xml') -PathType Leaf)) {
        throw "Unexpected assembly metadata or missing XML documentation in $Directory."
    }

    $deps = Get-Content -LiteralPath (Join-Path $Directory 'GridForge.deps.json') -Raw | ConvertFrom-Json
    $libraries = $deps.libraries.PSObject.Properties.Name
    if ($libraries -notcontains "GridForge/$($Version.MajorMinorPatch)" -or $libraries -match 'local-lsf') {
        throw "Expected GridForge $($Version.MajorMinorPatch) and published dependencies in $Directory."
    }

    # Ignore the compile/runtime-excluded references used only with sibling sources.
    $suffix = if ($Lean) { '.Lean' } else { '' }
    foreach ($name in 'FixedMathSharp', 'SwiftCollections', 'SwiftCollections.FixedMathSharp') {
        $id = "$name$suffix"
        $pin = $Project.SelectSingleNode("//PackageReference[@Include='$id' and not(@ExcludeAssets)]").GetAttribute('Version')
        if ($libraries -notcontains "$id/$pin" -or $deps.libraries."$id/$pin".type -ne 'package') {
            throw "Expected published $id $pin in $Directory."
        }
    }

    if ([bool]($libraries -like 'Chronicler.MemoryPackShim/*') -ne $Lean -or
        [bool]($libraries -like 'MemoryPack.Core/*') -eq $Lean) {
        throw "Unexpected MemoryPack dependencies in $Directory."
    }
}

Push-Location -LiteralPath (Join-Path $PSScriptRoot '../..')
try {
    $json = dotnet-gitversion -output json -nofetch
    if ($LASTEXITCODE -ne 0) { throw 'GitVersion failed.' }
    $version = $json | ConvertFrom-Json
    if ($version.MajorMinorPatch -notmatch '^\d+\.\d+\.\d+$' -or !$version.AssemblySemVer -or
        !$version.AssemblySemFileVer -or !$version.InformationalVersion) {
        throw 'GitVersion returned incomplete release metadata.'
    }

    [xml]$project = Get-Content -LiteralPath 'src/GridForge/GridForge.csproj' -Raw
    $buildArgs = @(
        '-p:UseLocalLsfStack=false'
        '-p:DisableTransitiveProjectReferences=false'
        # ZIP builds must not write NuGet packages to an inherited PackageOutputPath.
        '-p:GeneratePackageOnBuild=false'
        '-m:1'
        '-p:BuildInParallel=false'
        "-p:GitVersion_FullSemVer=$($version.MajorMinorPatch)"
        "-p:GitVersion_AssemblySemVer=$($version.AssemblySemVer)"
        "-p:GitVersion_AssemblySemFileVer=$($version.AssemblySemFileVer)"
        "-p:GitVersion_InformationalVersion=$($version.InformationalVersion)"
    )

    $artifacts = New-Item -ItemType Directory -Path 'artifacts' -Force
    $stage = New-Item -ItemType Directory -Path (Join-Path $artifacts.FullName ".release-$([guid]::NewGuid())")
    try {
        foreach ($config in 'Release', 'ReleaseLean') {
            $lean = $config -eq 'ReleaseLean'
            $build = Join-Path $stage.FullName $config
            dotnet build GridForge.slnx -c $config --artifacts-path $build "-p:DisableMemoryPack=$lean" @buildArgs
            if ($LASTEXITCODE -ne 0) { throw "$config build failed." }

            $label = $config.ToLowerInvariant()
            foreach ($framework in 'netstandard2.1', 'net10.0') {
                $directory = Join-Path $build "bin/GridForge/${label}_$framework"
                Assert-ReleaseOutput $directory $version $project $lean
                $name = "GridForge-v$($version.MajorMinorPatch)-$framework-$label.zip"
                [IO.Compression.ZipFile]::CreateFromDirectory($directory, (Join-Path $stage.FullName $name))
            }
        }

        # Preserve previous archives if either build, validation or compression fails.
        $archives = @(Get-ChildItem -LiteralPath $stage.FullName -File -Filter '*.zip')
        if ($archives.Count -ne 4) { throw "Expected four archives, found $($archives.Count)." }
        $output = New-Item -ItemType Directory -Path $OutputDirectory -Force
        Copy-Item -LiteralPath $archives.FullName -Destination $output.FullName -Force
        Write-Host "Created four archives for v$($version.MajorMinorPatch) in $($output.FullName)"
    } finally {
        if ($stage.Parent.FullName -eq $artifacts.FullName -and $stage.Name.StartsWith('.release-')) {
            Remove-Item -LiteralPath $stage.FullName -Recurse -Force
        }
    }
} finally {
    Pop-Location
}
