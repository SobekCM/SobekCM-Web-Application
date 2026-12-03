<#
.SYNOPSIS
Finds file and folder names in a SobekCM 5.2 site that differ only by case, and
( optionally ) renames the site's design and data files to lower case, ready for
a Linux web server.  Runs in Windows PowerShell 5.1 and PowerShell 7 ( pwsh,
also on Linux ).

.DESCRIPTION
Windows ignores the case of file names; Linux doesn't.  A 5.2 site that has run
on Windows for years has links and settings that name its files in whatever
case someone typed ( Banner.JPG, aggregations\UFDC\ufdc.xml, ... ), so on Linux
some of them are no longer found.  See LINUX.md, "File name case", for the two
ways to deal with that:

  1. ( recommended ) Put the site, and the item content folder, in a folder
     with ext4 case-folding turned on.  Linux then ignores case there, as
     Windows does, and nothing needs renaming.  But such a folder can't hold
     two names that differ only by case ( Logo.png and logo.png ), so copying
     the site in fails on each such pair.  Run this script WITHOUT -Apply
     first: it lists every pair, so they can be fixed on Windows beforehand.

  2. Rename the site's own design and data files to lower case ( -Apply ).
     This helps only where the code and the site's settings already ask for
     the lower-case name, so on its own it is NOT enough for 5.2 ( 6.0 also
     changed the code to always ask in lower case ).  Prefer case-folding.

It looks under -SiteFolder, deepest first, at:
  design\   data\   mySobek\ ( the folder itself and its templates, projects
                               and other files; never the files under
                               mySobek\InProcess, which keep the names they
                               were uploaded with )
-ContentFolder ( the "Image Server Network" folder holding the items' files )
is only ever checked for names that differ by case, never renamed: an item's
files keep the names its METS gives them.

Without -Apply nothing is renamed: it lists what it would rename and every pair
of names that differ only by case.  Running it again is harmless.  On Windows a
name that differs only in case is renamed through a temporary name, since a
direct rename to the same name in another case isn't always allowed.

.PARAMETER SiteFolder
The web site's folder ( the one holding design, data, mySobek, config ... ).

.PARAMETER ContentFolder
Optional: the items' content folder, checked for names that differ by case only.

.PARAMETER Apply
Rename design, data and mySobek names to lower case.  Without it, only lists.

.EXAMPLE
.\Rename-SiteFilesLowercase.ps1 -SiteFolder D:\Sites\mylibrary -ContentFolder D:\Content
Lists names that differ only by case ( and what -Apply would rename ).

.EXAMPLE
pwsh ./Rename-SiteFilesLowercase.ps1 -SiteFolder /srv/sobekcm/site -Apply
Renames the design, data and mySobek names to lower case.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string] $SiteFolder,
    [string] $ContentFolder,
    [switch] $Apply
)

$ErrorActionPreference = 'Stop'

# The site folders renamed; everything else in the site's folder ( bin files, config, default, plugins ... ) is left alone
$OwnFolders = @('design', 'data', 'mysobek')

$script:Renamed = 0
$script:Failed = 0
$script:Collisions = New-Object System.Collections.Generic.List[string]

function Test-HasUpper([string] $Name) {
    return ($Name -cne $Name.ToLowerInvariant())
}

function Rename-ToLower([string] $Path) {
    $name = Split-Path $Path -Leaf
    $lower = $name.ToLowerInvariant()
    $parent = Split-Path $Path -Parent
    $target = Join-Path $parent $lower

    if (-not $Apply) {
        Write-Verbose ("  would rename  " + $Path + "  ->  " + $lower)
        $script:Renamed++
        return
    }

    try {
        # Through a temporary name: Windows won't always rename to the same name in another case
        $temp = Join-Path $parent ('_lc_' + [Guid]::NewGuid().ToString('N') + '_' + $lower)
        Move-Item -LiteralPath $Path -Destination $temp
        Move-Item -LiteralPath $temp -Destination $target
        Write-Host ("  renamed  " + $Path + "  ->  " + $lower)
        $script:Renamed++
    }
    catch {
        Write-Warning ("Could not rename " + $Path + ": " + $_.Exception.Message)
        $script:Failed++
    }
}

# Looks at everything under a folder ( deepest first ), then the folder's own children: records names that differ only by
# case, and renames the rest to lower case when -Rename.  With -NoDescend, those child folders' contents are skipped.
function Convert-Folder([string] $Folder, [string[]] $NoDescend, [bool] $Rename) {
    $children = @(Get-ChildItem -LiteralPath $Folder -Force)

    # First everything inside each subfolder ( so a folder is renamed only after its contents )
    foreach ($child in $children) {
        if ($child.PSIsContainer -and (-not ($child.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            if ($NoDescend -notcontains $child.Name.ToLowerInvariant()) {
                Convert-Folder -Folder $child.FullName -NoDescend @() -Rename $Rename
            }
        }
    }

    # Then this folder's own children, unless two would end up with the same name
    $groups = $children | Group-Object { $_.Name.ToLowerInvariant() }
    foreach ($group in $groups) {
        if ($group.Count -gt 1) {
            $script:Collisions.Add((Join-Path $Folder ($group.Group.Name -join '  |  ')))
            continue
        }
        $item = $group.Group[0]
        if ($Rename -and (Test-HasUpper $item.Name)) {
            Rename-ToLower $item.FullName
        }
    }
}

if (-not (Test-Path -LiteralPath $SiteFolder -PathType Container)) {
    throw "Site folder '$SiteFolder' does not exist"
}

if (-not $Apply) {
    Write-Host "Dry run: nothing is renamed ( add -Apply to rename; -Verbose lists each name it would rename )." -ForegroundColor Yellow
}

Write-Host ("Site " + $SiteFolder) -ForegroundColor Cyan

# The site's own folders themselves ( mySobek -> mysobek ), each only if no other folder has its name in another case
foreach ($own in $OwnFolders) {
    $found = @(Get-ChildItem -LiteralPath $SiteFolder -Directory -Force | Where-Object { $_.Name.ToLowerInvariant() -eq $own })
    if ($found.Count -gt 1) {
        $script:Collisions.Add((Join-Path $SiteFolder ($found.Name -join '  |  ')))
        continue
    }
    if ($found.Count -eq 0) { continue }

    $folder = $found[0].FullName

    # Inside mySobek, the in-process folder holds files staged for new items: only it is renamed, not its contents
    $noDescend = @()
    if ($own -eq 'mysobek') { $noDescend = @('inprocess') }
    Convert-Folder -Folder $folder -NoDescend $noDescend -Rename $true

    if (Test-HasUpper $found[0].Name) {
        Rename-ToLower $folder
    }
}

# The rest of the site's folder ( config, default, plugins, ... ) and the content folder: only checked
foreach ($child in @(Get-ChildItem -LiteralPath $SiteFolder -Directory -Force)) {
    if ($OwnFolders -notcontains $child.Name.ToLowerInvariant()) {
        Convert-Folder -Folder $child.FullName -NoDescend @() -Rename $false
    }
}
if ($ContentFolder) {
    if (-not (Test-Path -LiteralPath $ContentFolder -PathType Container)) {
        throw "Content folder '$ContentFolder' does not exist"
    }
    Write-Host ("Content " + $ContentFolder + " ( checked only, never renamed; this can take a while )") -ForegroundColor Cyan
    Convert-Folder -Folder $ContentFolder -NoDescend @() -Rename $false
}

Write-Host ""
$verb = 'Would rename'
if ($Apply) { $verb = 'Renamed' }
Write-Host ($verb + ": " + $script:Renamed)
if ($script:Failed -gt 0) {
    Write-Warning ("Failed: " + $script:Failed)
}
if ($script:Collisions.Count -gt 0) {
    Write-Warning ("Names that differ only by case ( none of them renamed; delete or rename one, then run again ): " + $script:Collisions.Count)
    foreach ($c in $script:Collisions) { Write-Host ("  " + $c) }
}
else {
    Write-Host "No names that differ only by case." -ForegroundColor Green
}
