param(
    [ValidateSet("Production", "Demo")]
    [string] $Environment = "Production"
)

# Resolve paths from this script so it works from any current directory.
$projectRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $projectRoot "ChurchOrganizationSystem.csproj"
$outputDirectory = Join-Path $projectRoot "artifacts\publish\$Environment"

# Only the demo output includes demo-only runtime settings.
$publishArguments = @(
    "publish",
    $projectFile,
    "--configuration", "Release",
    "--output", $outputDirectory
)

if ($Environment -eq "Demo") {
    $publishArguments += "-p:PublishDemoSettings=true"
}

& dotnet @publishArguments
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed for the $Environment environment."
}

Write-Host "Published $Environment files to: $outputDirectory"
