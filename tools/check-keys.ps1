# Official/keyed build check (CI). Never prints the key values.
# 1) Laterna.exe --has-builtin-keys must exit 0 (keys built in and valid);
# 2) neither api_id nor api_hash may appear as text (ASCII or UTF-16, any case) in Laterna.exe or the compiled Laterna.dll.
param([Parameter(Mandatory)] [string] $Exe)
$ErrorActionPreference = 'Stop'
$id = "$env:TWP_API_ID".Trim(); $hash = "$env:TWP_API_HASH".Trim()
if (-not $id -or -not $hash) { throw 'TWP_API_ID / TWP_API_HASH are not set' }

$p = Start-Process -FilePath $Exe -ArgumentList '--has-builtin-keys' -PassThru
if (-not $p.WaitForExit(30000)) { Stop-Process -Id $p.Id -Force; throw '--has-builtin-keys did not exit in 30 s' }
if ($p.ExitCode -ne 0) { throw "Built-in keys missing or invalid (exit $($p.ExitCode))" }

$dlls = @(Get-ChildItem src/Twp.Desktop/obj -Recurse -Filter Laterna.dll | Where-Object FullName -match 'win-x64' | ForEach-Object FullName)
# Laterna.exe is compressed (single file): only the uncompressed Laterna.dll proves anything, so it must be there.
if ($dlls.Count -eq 0) { throw 'No compiled Laterna.dll found under src/Twp.Desktop/obj to check' }
$files = @($Exe) + $dlls
$latin1 = [Text.Encoding]::Latin1
# api_id is a short number: match it only as a whole number (no digit before/after), or 7-8 digits could be found by
# chance in 50 MB of data. The 32-hex api_hash is matched as is (any case).
function Test-Leak([string] $text, [string] $v, [bool] $number) {
  foreach ($form in @($v, ($v.ToCharArray() -join "`0"))) {
    $p = [regex]::Escape($form)
    if ($number) { $p = '(?<![0-9]\x00?)' + $p + '(?!\x00?[0-9])' }
    if ([regex]::IsMatch($text, $p, 'IgnoreCase')) { return $true }
  }
  return $false
}
foreach ($f in $files) {
  $text = $latin1.GetString([IO.File]::ReadAllBytes($f))
  if ((Test-Leak $text $id $true) -or (Test-Leak $text $hash $false)) { throw "A key value is readable as text in $(Split-Path $f -Leaf)" }
}
Write-Host "Keys built in and masked ($($files.Count) files checked)."
