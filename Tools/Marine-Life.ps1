param([ValidateSet('install','validate','validateRuntime','capture','remove')][string]$Command='validate')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dir=Join-Path $root 'Library\MarineLifeCommands'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
$id=[guid]::NewGuid().ToString('N')
$path=Join-Path $dir 'request.json'
if(Test-Path -LiteralPath $path){throw 'A marine-life command is already pending.'}
$json=@{id=$id;command=$Command}|ConvertTo-Json -Compress
[IO.File]::WriteAllText((Join-Path $dir 'request.tmp'),$json)
Move-Item -LiteralPath (Join-Path $dir 'request.tmp') -Destination $path
$deadline=[DateTime]::UtcNow.AddSeconds(55)
while([DateTime]::UtcNow -lt $deadline){
  $responsePath=Join-Path $dir 'response.json'
  if(Test-Path -LiteralPath $responsePath){
    try{$response=Get-Content -LiteralPath $responsePath -Raw | ConvertFrom-Json}catch{Start-Sleep -Milliseconds 200;continue}
    if($response.id -eq $id){if(-not $response.success){throw $response.message};$response|ConvertTo-Json;return}
  }
  Start-Sleep -Milliseconds 200
}
throw 'Unity has not acknowledged the marine-life command; inspect compilation/status.'
