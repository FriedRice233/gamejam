$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath('D:/gamejam-main')
$audit=Get-Content -LiteralPath (Join-Path $projectRoot 'ArtDirection/player-redesign-v03/legacy-asset-audit.json') -Raw | ConvertFrom-Json
$targets=@($audit.safeDeletionAfterSceneReassignment | ForEach-Object {
 $full=[IO.Path]::GetFullPath((Join-Path $projectRoot $_.relativePath))
 if(-not $full.StartsWith($projectRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw "Target outside project: $full"}
 if($full -ne [IO.Path]::GetFullPath($_.absolutePath)){throw "Audit target mismatch: $full"}
 [pscustomobject]@{relative=$_.relativePath;full=$full;directory=$_.directory}
})
$guidPattern=($audit.guids.guid -join '|')
$files=@(& rg -l --glob '*.unity' --glob '*.prefab' --glob '*.asset' --glob '*.mat' --glob '*.controller' --glob '*.anim' $guidPattern (Join-Path $projectRoot 'Assets'))
$external=@($files | Where-Object {
 $full=[IO.Path]::GetFullPath($_);$excluded=$false
 foreach($target in $targets){
  if($full -eq $target.full -or ($target.directory -and $full.StartsWith($target.full+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase))){$excluded=$true;break}
 }
 -not $excluded
})
if($external.Count){throw "Old art still referenced by: $($external -join ', ')"}
$deleted=[Collections.Generic.List[string]]::new()
foreach($target in $targets){
 if(Test-Path -LiteralPath $target.full){
  $resolved=(Resolve-Path -LiteralPath $target.full).Path
  if($resolved -ne $target.full -or -not $resolved.StartsWith($projectRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw "Unsafe resolved deletion path: $resolved"}
  Remove-Item -LiteralPath $resolved -Recurse:$target.directory -Force
  $deleted.Add($target.relative)
 }
}
@{completedUtc=[DateTime]::UtcNow.ToString('o');oldGuids=$audit.guids.guid;externalReferencesBeforeDelete=$external;deleted=$deleted.ToArray();result='PASS'} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $projectRoot 'ArtDirection/player-redesign-v03/legacy-cleanup.json') -Encoding utf8
$deleted

