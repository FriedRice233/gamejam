param(
    [ValidateSet('status', 'refresh', 'play', 'stop', 'pause', 'resume', 'clearErrors', 'openScene', 'installSprites', 'validateSprites', 'restoreSprites', 'previewSprites', 'inspectLevelArt', 'captureGame', 'showGame', 'placeLevelArt', 'useAzureBackground', 'useOriginalBackground', 'inspectBackground', 'captureBackground', 'snapshotBackgroundScene', 'verifyBackgroundMotion', 'installReferenceReef', 'verifyReferenceReef', 'overviewReferenceReef', 'saveReferenceReef', 'captureReferenceReef', 'verifyReefRuntime', 'applyReefPresentation', 'armReefStartup', 'verifyReefStartup', 'installReefDepth', 'verifyReefDepth', 'installReefDressing', 'verifyReefDressing', 'installReefVolume', 'installReefClarity', 'captureMarkedWall', 'installWallArt', 'verifyWallArt', 'captureWallArt', 'captureWallArtLive', 'verifyPreviousWalls', 'capturePreviousWallsLive', 'installWallClarity', 'verifyWallClarity', 'captureWallClarityBefore', 'captureWallClarityAfter', 'captureWallClarityLive', 'verifyReefClarity', 'captureReefClarityBefore', 'captureReefClarityAfter', 'verifyFishMotion', 'sampleFishMotion', 'installFishPixels', 'verifyFishPixels', 'previewFishPixels', 'installPlayerArt', 'installPlayerCollision', 'verifyPlayerCollision', 'validatePlayerArt', 'previewPlayerArt', 'verifyPlayerArtRuntime', 'capturePlayerArt', 'inspectReefAudio', 'installReefAudio', 'verifyReefAudio', 'sampleReefAudio', 'verifyReplacedAudio', 'sampleReplacedAudio', 'sampleHitAudio', 'installCombatAudio', 'verifyCombatAudio', 'verifyAudioLimiter', 'installSkillMixer', 'sampleCombatAudio', 'installMonsterArt', 'validateMonsterArt', 'previewMonsterArt', 'sampleMonsterArt', 'captureMonsterGameplay', 'installUpdatedRules', 'validateUpdatedRules', 'sampleUpdatedRules', 'captureUpdatedRulesUI', 'snapshotMonsterScene', 'saveMonsterScene', 'togglePlayerArtMenu', 'reloadPlayerArtScripts', 'verifyPlayerMotion', 'capturePlayerMotion', 'verifyPlayerGrowth', 'capturePlayerGrowth', 'verifyMelee', 'captureMelee', 'verifySkillVfx', 'captureSkillVfx', 'verifyExpandedSkills', 'captureExpandedSkills', 'verifySkillAcquisition', 'captureSkillAcquisition', 'verifySkillCards', 'verifyLocalization', 'captureLocalization', 'captureSkillCards', 'installSkillCardArt', 'installPrismShark', 'validatePrismShark', 'verifyPrismShark', 'capturePrismShark', 'verifyEnemyVfx', 'captureEnemyVfx', 'installHealthBarUI', 'verifyHealthBarUI', 'captureHealthBarUI')]
    [string]$Command = 'status',
    [string]$Scene,
    [int]$TimeoutSeconds = 30
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$linkRoot = Join-Path $projectRoot 'Library\CodexLocalLink'
$statusPath = Join-Path $linkRoot 'status.json'
if (-not (Test-Path -LiteralPath $statusPath)) {
    throw 'Unity is not connected yet. Open this project and wait for scripts to compile.'
}

$requestId = [guid]::NewGuid().ToString('N')
$request = @{ id = $requestId; command = $Command; scene = $Scene } | ConvertTo-Json -Compress
$requestPath = Join-Path $linkRoot 'request.json'
if (Test-Path -LiteralPath $requestPath) {
    throw 'Another command is pending. Wait for Unity to process it.'
}
$temporaryPath = Join-Path $linkRoot ($requestId + '.tmp')
[IO.File]::WriteAllText($temporaryPath, $request)
Move-Item -LiteralPath $temporaryPath -Destination $requestPath

$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
while ([DateTime]::UtcNow -lt $deadline) {
    $responsePath = Join-Path $linkRoot ('response-' + $requestId + '.json')
    if (-not (Test-Path -LiteralPath $responsePath)) { $responsePath = Join-Path $linkRoot 'response.json' }
    if (Test-Path -LiteralPath $responsePath) {
        try { $response = Get-Content -LiteralPath $responsePath -Raw | ConvertFrom-Json }
        catch [System.IO.IOException] { Start-Sleep -Milliseconds 250; continue }
        if ($response.id -eq $requestId) {
            if (-not $response.success) { throw $response.message }
            if ($Command -eq 'status') {
                try { Get-Content -LiteralPath $statusPath -Raw }
                catch [System.IO.IOException] { Start-Sleep -Milliseconds 250; continue }
            }
            else { $response | ConvertTo-Json }
            return
        }
    }
    Start-Sleep -Milliseconds 250
}
throw 'Unity did not acknowledge the command before timeout. Check for an import or a modal dialog.'
