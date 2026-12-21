# Run in Windows PowerShell 5.1 x64, as a standard user, on Windows 11.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$image = (Resolve-Path (Join-Path (Split-Path $root -Parent) 'dist\5qdPanel.setup.exe')).Path
# Load production types from the precompiled assembly; no compilation in this test.
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.IO.Compression
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($image))
$check = Start-Process -FilePath $image -ArgumentList '--verify-build' -PassThru -Wait
if ($check.ExitCode -ne 0) { throw 'Compiled installer verification failed' }
if (-not [UtilitySetup.Engine]::Compatible()) { throw 'Windows 11 x64 required' }
$xaml = [IO.File]::ReadAllText((Join-Path $root 'wizard\window.xaml'))
$window = [Windows.Markup.XamlReader]::Parse($xaml)
if (-not $window.FindName('Next')) { throw 'Wizard XAML invalid' }

$id = [guid]::NewGuid().ToString()
$test = Join-Path $env:LOCALAPPDATA "UtilitySetup-Test-$id"
$publish = Join-Path $test 'publish'
$dest = Join-Path $test 'installed'
$dist = Join-Path $test 'dist'
$meta = Join-Path $test 'product.json'
$name = "Setup-test-$id"
New-Item $publish -ItemType Directory -Force | Out-Null
$release = [UtilitySetup.Package]::Embedded()
$zip = [IO.Compression.ZipArchive]::new($release.Stream())
try {
    $inStream = $zip.GetEntry(('app/' + $release.Product.entry)).Open()
    $outStream = [IO.File]::Create((Join-Path $publish '5quad Panel.exe'))
    try { $inStream.CopyTo($outStream) } finally { $inStream.Dispose(); $outStream.Dispose() }
} finally { $zip.Dispose() }
function Build-Fixture($version, $body, $entry='5quad Panel.exe', $series=0) {
    [IO.File]::WriteAllText((Join-Path $publish 'a.txt'),$body)
    [IO.File]::WriteAllText($meta,(@{id=$id;name=$name;version=$version;entry=$entry;series=$series} | ConvertTo-Json))
    & python (Join-Path $root 'build.py') --publish $publish --product $meta --package (Join-Path $dist 'fixture.zip')
    if ($LASTEXITCODE) { throw 'Packaging failed' }
}
function Load-Fixture {
    $p = [UtilitySetup.Package]::OpenFile((Join-Path $dist 'fixture.zip'))
    $script:e = New-Object UtilitySetup.Engine($p.Product,$p,$image)
    $script:s = New-Object UtilitySetup.State
    $s.product=$p.Product; $s.directory=$dest; $s.desktop=$true; $s.menu=$true; $s.startup=$true
}
function Require($condition,$text) { if (-not $condition) { throw $text } }
Build-Fixture '1.0' 'first'; Load-Fixture
Require ($e.Execute($s,$false,$null) -eq '') 'Install produced a warning'
Require (([IO.File]::ReadAllText((Join-Path $dest 'a.txt'))) -eq 'first') 'Application files missing'
$data = $s.product.Data($true)
[IO.Directory]::CreateDirectory($data) | Out-Null
[IO.File]::WriteAllText((Join-Path $data 'profiles.json'),'preserve')
[IO.File]::WriteAllText((Join-Path $dest 'unmanaged.txt'),'third-party')
$stateRoot = $s.product.Base
$arp = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\UtilitySetup-$id"
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$link = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$name.lnk"
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$first = Start-Process -FilePath (Join-Path $dest '5quad Panel.exe') -ArgumentList '--verify-install' -PassThru -Wait
Require ($first.ExitCode -eq 0) 'Installed application verification failed'
Require ((Test-Path $arp) -and (Test-Path $link) -and (Test-Path $menu)) 'Integration failed'
Require ((Get-ItemProperty $runKey)."UtilitySetup-$id") 'Startup value missing'
Build-Fixture '1.1' 'second'; Load-Fixture
# Keep an old file locked. The engine first replaces a.txt, then hits the lock.
$lock = [IO.File]::Open((Join-Path $dest '5quad Panel.exe'),'Open','Read','None')
try { $failed=$false; try { $null=$e.Execute($s,$false,$null) } catch { $failed=$true } } finally { $lock.Dispose() }
Require $failed 'Locked update should fail'
Require (([IO.File]::ReadAllText((Join-Path $dest 'a.txt'))) -eq 'first') 'Rollback failed'
Require ($e.Read().product.version -eq '1.0') 'Version changed after failure'
Require ($e.Execute($s,$false,$null) -eq '') 'Upgrade failed'
Require ($e.Read().product.version -eq '1.1') 'Wrong installed version'
Require ((Get-ChildItem (Join-Path $stateRoot 'Backups') -Filter '*.zip').Count -ge 1) 'No pre-upgrade backup'
Require (([IO.File]::ReadAllText((Join-Path $data 'profiles.json'))) -eq 'preserve') 'Settings changed'
Require ($e.Execute($s,$false,$null) -eq '') 'Same-version repair failed'
# Keep the stable product ID while upgrading to the new display and executable names.
$oldMenu=$menu; $oldLink=$link; $name="5qdPanel-test-$id"
Rename-Item (Join-Path $publish '5quad Panel.exe') '5qdPanel.exe'
Build-Fixture '1.2' 'renamed' '5qdPanel.exe'; Load-Fixture
Require ($e.Execute($s,$false,$null) -eq '') 'Rebrand upgrade failed'
$link=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$name.lnk"
$menu=Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
Require ((Test-Path $menu) -and (Test-Path $link) -and -not (Test-Path $oldMenu) -and -not (Test-Path $oldLink)) 'Shortcut migration failed'
$target = Join-Path $dest '5qdPanel.exe'
Require ((Test-Path $target) -and -not (Test-Path (Join-Path $dest '5quad Panel.exe'))) 'Executable migration failed'
Require ((Get-ItemProperty $arp).DisplayName -eq $name) 'Installed Apps name failed'
Require ((Get-ItemProperty $runKey)."UtilitySetup-$id" -eq ('"'+$target+'" --logon')) 'Startup migration failed'
Require (([IO.File]::ReadAllText((Join-Path $data 'profiles.json'))) -eq 'preserve') 'Rebrand lost user data'
Build-Fixture '1.5.3' 'test build' '5qdPanel.exe'; Load-Fixture
Require ($e.Execute($s,$false,$null) -eq '') 'Test series installation failed'
Build-Fixture '1.0' 'stable' '5qdPanel.exe' 1; Load-Fixture
Require ($e.Execute($s,$false,$null) -eq '') 'Stable series upgrade failed'
Require ($e.Read().product.series -eq 1 -and $e.Read().product.version -eq '1.0') 'Incorrect stable version'
Require (([IO.File]::ReadAllText((Join-Path $data 'profiles.json'))) -eq 'preserve') 'Stable upgrade lost data'
$export=Join-Path $test 'export.zip' 
Require ($e.Execute($null,$false,$export) -eq '') 'Keep-data uninstall failed'
Require ((Test-Path $export) -and (Test-Path $data) -and (Test-Path (Join-Path $dest 'unmanaged.txt'))) 'Data or third-party files missing'
Require (-not ((Test-Path $arp) -or (Test-Path $link) -or (Test-Path $menu))) 'Registration left behind'
Require (-not (Get-ItemProperty $runKey)."UtilitySetup-$id") 'Startup value left behind'
$zip=[IO.Compression.ZipArchive]::new([IO.File]::OpenRead($export))
try {Require ($null -ne $zip.GetEntry('roaming/profiles.json')) 'Missing exported profile'} finally {$zip.Dispose()}
# The first install requires an empty destination. Reinstall elsewhere.
$s.directory=Join-Path $test 'installed-again'
Require ($e.Execute($s,$false,$null) -eq '') 'Reinstallation failed'
Require ($e.Execute($null,$true,$null) -eq '') 'Full uninstall failed'
Require (-not (Test-Path $data)) 'Data folder remains'
Require (-not (Test-Path $stateRoot)) 'Maintenance folder remains'
# Two pre-existing menu names and one desktop name belong to someone else.
# Test the same conflict on a fresh install, a failed integration, repair and removal.
$foreignMenu=Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$foreignMenu2=Join-Path ([Environment]::GetFolderPath('Programs')) "$name (2).lnk"
$foreignDesktop=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$name.lnk"
$ourMenu=Join-Path ([Environment]::GetFolderPath('Programs')) "$name (3).lnk"
$ourDesktop=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$name (2).lnk"
$shell=New-Object -ComObject WScript.Shell
$hashes=@{}
foreach($path in $foreignMenu,$foreignMenu2,$foreignDesktop){
    $lnk=$shell.CreateShortcut($path); $lnk.TargetPath=Join-Path $env:SystemRoot 'explorer.exe'; $lnk.Save()
    $hashes[$path]=(Get-FileHash -LiteralPath $path).Hash
}
# Force an error after creating the new shortcuts. Rollback must preserve the originals.
New-ItemProperty -Path $runKey -Name "UtilitySetup-$id" -Value 'foreign startup' -Force | Out-Null
$failed=$false
try { $null=$e.Execute($s,$false,$null) } catch { $failed=$true }
Require ($failed -and -not (Test-Path $ourMenu) -and -not (Test-Path $ourDesktop)) 'Shortcut rollback failed'
Remove-ItemProperty -Path $runKey -Name "UtilitySetup-$id"
Require ($e.Execute($s,$false,$null) -eq '') 'Shortcut collision blocked installation'
Require ($e.Read().menuSlot -eq 2 -and $e.Read().desktopSlot -eq 1) 'Shortcut names were not saved'
Require ((Test-Path $ourMenu) -and (Test-Path $ourDesktop)) 'Missing alternate shortcut'
Require ($shell.CreateShortcut($ourMenu).TargetPath -eq (Join-Path $s.directory '5qdPanel.exe')) 'Alternate shortcut target'
Require ($e.Execute($s,$false,$null) -eq '') 'Slot reuse failed on repair'
Require ($e.Read().menuSlot -eq 2 -and $e.Read().desktopSlot -eq 1) 'Repair created another shortcut'
$s.desktop=$false
Require ($e.Execute($s,$false,$null) -eq '' -and -not (Test-Path $ourDesktop)) 'Deselect desktop shortcut failed'
Require ($e.Execute($null,$true,$null) -eq '') 'Uninstall with conflicting shortcuts failed'
Require (-not (Test-Path $ourMenu)) 'Alternate Start shortcut left behind'
foreach($path in $hashes.Keys){
    Require ((Get-FileHash -LiteralPath $path).Hash -eq $hashes[$path]) 'Foreign shortcut changed'
    Remove-Item -LiteralPath $path
}
'Passed Start and desktop shortcut collision, rollback, repair and removal checks.'
Remove-Item -LiteralPath $test -Recurse -Force
'Passed install, rollback, update, repair, export, and both removal modes.'
