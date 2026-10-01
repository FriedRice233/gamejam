$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$manifest=Get-Content -LiteralPath "$PSScriptRoot\replacement-manifest.json" -Raw | ConvertFrom-Json
foreach($item in $manifest){
  $dest=Join-Path $root $item.Path
  $backup=Join-Path "$PSScriptRoot\originals" $item.Path
  if((Get-FileHash -LiteralPath $backup).Hash -ne $item.OriginalSHA256){throw "Backup mismatch: $backup"}
  $current=(Get-FileHash -LiteralPath $dest).Hash
  if($current -ne $item.InstalledSHA256 -and $current -ne $item.OriginalSHA256){throw "A newer image exists; inspect before restoring: $dest"}
}
foreach($item in $manifest){Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\originals" $item.Path) -Destination (Join-Path $root $item.Path)}
Write-Host 'Restored all nine original PNG files. Unity metadata and gameplay files were not changed.'
