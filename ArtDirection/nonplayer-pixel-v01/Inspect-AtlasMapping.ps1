$ErrorActionPreference = 'Stop'
$root = 'D:\gamejam-main'
$inventory = Get-Content -LiteralPath "$PSScriptRoot\original-inventory.json" -Raw | ConvertFrom-Json
$all = @()
foreach ($asset in $inventory) {
  if ($asset.Path -like '*\Crab.png') { continue }
  $meta = Get-Content -LiteralPath (Join-Path $root ($asset.Path + '.meta')) -Raw
  $guid = [regex]::Match($meta, '(?m)^guid: (\w+)').Groups[1].Value
  $aliases = @{}
  foreach ($alias in [regex]::Matches($meta, '(?m)^      213: (-?\d+)\r?\n    second: (.*)')) { $aliases[$alias.Groups[1].Value] = $alias.Groups[2].Value.Trim() }
  $frames = @([regex]::Matches($meta, '(?ms)^    - serializedVersion: 2\r?\n      name: (.*?)\r?\n      rect:.*?\r?\n        x: (\S+)\r?\n        y: (\S+)\r?\n        width: (\S+)\r?\n        height: (\S+).*?\r?\n      internalID: (-?\d+)') | ForEach-Object {
    [pscustomobject]@{Name=$_.Groups[1].Value; X=[int]$_.Groups[2].Value; Y=[int]$asset.Height-[int]$_.Groups[3].Value-[int]$_.Groups[5].Value; Width=[int]$_.Groups[4].Value; Height=[int]$_.Groups[5].Value; ID=$_.Groups[6].Value}
  } | Sort-Object Y,X)
  $clips = @(Get-ChildItem -LiteralPath "$root\Assets\Animations" -Recurse -Filter '*.anim' | ForEach-Object {
    $text = Get-Content -LiteralPath $_.FullName -Raw
    if ($text -notmatch $guid) { return }
    $ids = [regex]::Matches($text, ('value: \{fileID: (-?\d+), guid: '+$guid)) | ForEach-Object {$_.Groups[1].Value}
    $used = @($ids | ForEach-Object { $id=$_; $match=@($frames | Where-Object ID -eq $id | Select-Object -ExpandProperty Name); if($match.Count) { $match } elseif ($aliases.ContainsKey($id)) { $aliases[$id] } })
    [pscustomobject]@{Name=$_.FullName.Substring($root.Length+1); Frames=$used; Valid=($ids.Count -eq $used.Count)}
  })
  $all += [pscustomobject]@{Path=$asset.Path; Width=$asset.Width; Height=$asset.Height; GUID=$guid; Frames=$frames; Clips=$clips}
}
$all | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$PSScriptRoot\atlas-mapping.json" -Encoding UTF8
$all | ForEach-Object { [pscustomobject]@{Path=$_.Path; Frames=$_.Frames.Count; Clips=$_.Clips} } | ConvertTo-Json -Depth 6
