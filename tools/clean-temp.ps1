param(
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$ProjectRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$ProtectedNames = @(
    "Data",
    "Storage",
    "Templates",
    "TemplateLayouts",
    "Backups",
    "Assets",
    "Models",
    "Views",
    "ViewModels",
    "Services",
    "Controls",
    "Helpers",
    "Resources"
)

$DeletedFolders = 0
$DeletedFiles = 0
$SkippedProtected = 0

function Write-Step {
    param([string]$Message)
    Write-Host $Message -ForegroundColor Cyan
}

function Get-RelativePath {
    param([string]$Path)

    $rootPath = [System.IO.Path]::GetFullPath($ProjectRoot.Path).TrimEnd('\', '/')
    $fullPath = [System.IO.Path]::GetFullPath($Path)

    if ($fullPath.StartsWith($rootPath, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $fullPath.Substring($rootPath.Length).TrimStart('\', '/')
    }

    return $fullPath
}

function Test-InProject {
    param([string]$Path)

    $fullPath = [System.IO.Path]::GetFullPath($Path)
    $rootPath = [System.IO.Path]::GetFullPath($ProjectRoot.Path)
    return $fullPath.StartsWith($rootPath, [System.StringComparison]::OrdinalIgnoreCase)
}

function Test-ProtectedPath {
    param([string]$Path)

    $fullPath = [System.IO.Path]::GetFullPath($Path)
    $rootPath = [System.IO.Path]::GetFullPath($ProjectRoot.Path)

    foreach ($name in $ProtectedNames) {
        $protectedPath = [System.IO.Path]::GetFullPath((Join-Path $rootPath $name))
        if ($fullPath.Equals($protectedPath, [System.StringComparison]::OrdinalIgnoreCase) -or
            $fullPath.StartsWith($protectedPath + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
            return $true
        }
    }

    return $false
}

function Remove-SafeItem {
    param(
        [string]$Path,
        [string]$Kind
    )

    if (-not (Test-Path -LiteralPath $Path)) {
        return
    }

    $resolved = Resolve-Path -LiteralPath $Path
    if (-not (Test-InProject $resolved.Path)) {
        Write-Host "SKIP outside project: $($resolved.Path)" -ForegroundColor Yellow
        return
    }

    if (Test-ProtectedPath $resolved.Path) {
        $script:SkippedProtected++
        Write-Host "SKIP protected: $(Get-RelativePath $resolved.Path)" -ForegroundColor Yellow
        return
    }

    if ($DryRun) {
        Write-Host "WOULD DELETE $Kind`: $(Get-RelativePath $resolved.Path)" -ForegroundColor Gray
        return
    }

    try {
        if ($Kind -eq "folder") {
            Remove-Item -LiteralPath $resolved.Path -Recurse -Force
            $script:DeletedFolders++
        }
        else {
            Remove-Item -LiteralPath $resolved.Path -Force
            $script:DeletedFiles++
        }

        Write-Host "Deleted $Kind`: $(Get-RelativePath $resolved.Path)" -ForegroundColor Green
    }
    catch {
        Write-Host "Could not delete $Kind $(Get-RelativePath $resolved.Path): $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

Write-Host ""
Write-Host "School ID Management cleanup tool" -ForegroundColor Cyan
Write-Host "Project: $($ProjectRoot.Path)"
Write-Host ""
Write-Host "This tool only removes safe build/cache/temp artifacts inside this project." -ForegroundColor Yellow
Write-Host "Protected data folders will not be deleted: Data, Storage, Templates, TemplateLayouts, Backups." -ForegroundColor Yellow
Write-Host ""

$runningApp = Get-Process -Name "SchoolIdManagementSystem" -ErrorAction SilentlyContinue
if ($runningApp) {
    Write-Host "Please close the School ID Management System before cleaning/building." -ForegroundColor Red
    Write-Host "The app is currently running, so build files may be locked. No files were deleted." -ForegroundColor Red
    exit 1
}

if ($DryRun) {
    Write-Step "Dry run mode: no files will be deleted."
}
else {
    Write-Step "Cleanup mode: safe temporary/build files will be deleted."
}

Write-Step "Checking safe build/cache/publish folders..."
$BuildFolders = @("bin", "obj", ".vs", "publish", "installer\Output")
foreach ($folder in $BuildFolders) {
    Remove-SafeItem -Path (Join-Path $ProjectRoot.Path $folder) -Kind "folder"
}

Write-Step "Checking safe temporary files..."
$TempFiles = Get-ChildItem -LiteralPath $ProjectRoot.Path -Recurse -Force -File -ErrorAction SilentlyContinue |
    Where-Object {
        $_.Extension -eq ".tmp" -and
        -not (Test-ProtectedPath $_.FullName)
    }

foreach ($file in $TempFiles) {
    Remove-SafeItem -Path $file.FullName -Kind "file"
}

Write-Host ""
Write-Host "Cleanup summary" -ForegroundColor Cyan
if ($DryRun) {
    Write-Host "Deleted folders: 0 (dry run)"
    Write-Host "Deleted files: 0 (dry run)"
}
else {
    Write-Host "Deleted folders: $DeletedFolders"
    Write-Host "Deleted files: $DeletedFiles"
}
Write-Host "Skipped protected folders/items: $SkippedProtected"
Write-Host ""
Write-Host "Suggested clean build commands:" -ForegroundColor Cyan
Write-Host "dotnet clean"
Write-Host "dotnet restore --ignore-failed-sources"
Write-Host "dotnet build"
Write-Host "dotnet run"
