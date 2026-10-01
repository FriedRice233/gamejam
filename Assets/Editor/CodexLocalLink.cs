using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Editor-only, local-file connection. It opens no network ports and is excluded from builds.
[InitializeOnLoad]
public static class CodexLocalLink
{
    private static readonly string ProjectPath = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    private static readonly string LinkPath = Path.Combine(ProjectPath, "Library", "CodexLocalLink");
    private static readonly Queue<string> Errors = new Queue<string>();
    private static double nextUpdate;

    [Serializable]
    private class Request
    {
        public string id;
        public string command;
        public string scene;
    }

    [Serializable]
    private class Response
    {
        public string id;
        public bool success;
        public string message;
    }

    [Serializable]
    private class Status
    {
        public string updatedUtc;
        public string projectPath;
        public string unityVersion;
        public int processId;
        public bool isPlaying;
        public bool isPaused;
        public bool isCompiling;
        public string scene;
        public bool sceneDirty;
        public string[] rootObjects;
        public string[] recentErrors;
    }

    static CodexLocalLink()
    {
        Directory.CreateDirectory(LinkPath);
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Update;
    }

    [MenuItem("Tools/Codex/Open Game Level")]
    public static void OpenGame()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return;
            EditorSceneManager.OpenScene("Assets/Scenes/Level 1.unity");
        };
    }

    private static void OnLog(string message, string stackTrace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        Errors.Enqueue(message + "\n" + stackTrace);
        while (Errors.Count > 20) Errors.Dequeue();
    }

    private static void WriteJson(string filename, object value)
    {
        string target = Path.Combine(LinkPath, filename);
        string temporary = target + ".tmp";
        File.WriteAllText(temporary, JsonUtility.ToJson(value, true));
        if (File.Exists(target)) File.Replace(temporary, target, null);
        else File.Move(temporary, target);
    }

    private static void Update()
    {
        if (EditorApplication.timeSinceStartup < nextUpdate) return;
        nextUpdate = EditorApplication.timeSinceStartup + 1;
        try
        {
            if (!EditorApplication.isCompiling && !EditorApplication.isUpdating) ProcessRequest();
            Scene scene = SceneManager.GetActiveScene();
            var roots = new List<string>();
            if (scene.IsValid() && scene.isLoaded)
                foreach (GameObject root in scene.GetRootGameObjects()) roots.Add(root.name);
            WriteJson("status.json", new Status
            {
                updatedUtc = DateTime.UtcNow.ToString("o"),
                projectPath = ProjectPath,
                unityVersion = Application.unityVersion,
                processId = System.Diagnostics.Process.GetCurrentProcess().Id,
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                isCompiling = EditorApplication.isCompiling,
                scene = scene.path,
                sceneDirty = scene.isDirty,
                rootObjects = roots.ToArray(),
                recentErrors = Errors.ToArray()
            });
        }
        catch (IOException) { /* Retry if a client is briefly reading a file. */ }
    }

    private static void ProcessRequest()
    {
        string path = Path.Combine(LinkPath, "request.json");
        if (!File.Exists(path)) return;
        string json = File.ReadAllText(path);
        if (RegrowthCombatAudioValidation.IsSampling || RegrowthLocalizationValidation.IsCapturing)
        {
            var pending = JsonUtility.FromJson<Request>(json);
            // An asynchronous recording or capture owns the isolated test state.
            // Leave other requests queued until its cleanup has completed.
            if (pending != null && pending.command != "status" && pending.command != "stop" &&
                pending.command != "pause" && pending.command != "resume" &&
                pending.command != "showGame" && pending.command != "clearErrors") return;
        }
        File.Delete(path);
        var response = new Response();
        try
        {
            Request request = JsonUtility.FromJson<Request>(json);
            if (request == null || string.IsNullOrEmpty(request.id))
                throw new ArgumentException("A request id is required.");
            response.id = request.id;
            switch (request.command)
            {
                case "status": break;
                case "refresh": AssetDatabase.Refresh(); break;
                case "play":
                    if (!EditorApplication.isPlaying) EditorApplication.isPlaying = true;
                    break;
                case "stop": EditorApplication.isPlaying = false; break;
                case "pause": EditorApplication.isPaused = true; break;
                case "resume": EditorApplication.isPaused = false; break;
                case "clearErrors": Errors.Clear(); break;
                case "installSprites": SelectedSpriteInstaller.Install(); break;
                case "validateSprites": SelectedSpriteInstaller.Validate(); break;
                case "restoreSprites": SelectedSpriteInstaller.Restore(); break;
                case "previewSprites": SelectedFishArtPreview.Open(); break;
                case "inspectLevelArt": SelectedLevelArtSetup.Inspect(); break;
                case "placeLevelArt": SelectedLevelArtSetup.Install(); break;
                case "captureGame": SelectedLevelArtSetup.CaptureGame(); break;
                case "showGame": SelectedLevelArtSetup.ShowGame(); break;
                case "useAzureBackground": BackgroundArtSetup.UseAzure(); break;
                case "useOriginalBackground": BackgroundArtSetup.UseOriginal(); break;
                case "inspectBackground": BackgroundArtSetup.Inspect(); break;
                case "verifyBackgroundMotion": BackgroundArtSetup.VerifyMotion(); break;
                case "captureBackground": BackgroundArtSetup.Capture(); break;
                case "snapshotBackgroundScene": BackgroundArtSetup.SnapshotScene(); break;
                case "installReferenceReef": ReferenceReefSetup.Install(); break;
                case "verifyReferenceReef": ReferenceReefSetup.Verify(); break;
                case "overviewReferenceReef": ReferenceReefSetup.Overview(); break;
                case "saveReferenceReef": ReferenceReefSetup.Save(); break;
                case "captureReferenceReef": ReferenceReefSetup.CaptureGame(); break;
                case "verifyReefRuntime": ReferenceReefRuntimeValidation.Verify(); break;
                case "applyReefPresentation": ReferenceReefSetup.ApplyPresentation(); break;
                case "armReefStartup": ReferenceReefStartupValidation.Arm(); break;
                case "verifyReefStartup": ReferenceReefStartupValidation.Verify(); break;
                case "installReefDepth": ReferenceReefDepthSetup.Install(); break;
                case "verifyReefDepth": ReferenceReefDepthValidation.Verify(); break;
                case "installReefDressing": ReferenceReefDressingSetup.Install(); break;
                case "verifyReefDressing": ReferenceReefDressingValidation.Verify(); break;
                case "installReefVolume": ReferenceReefVolumeSetup.Install(); break;
                case "installReefClarity": ReferenceReefClaritySetup.Install(); break;
                case "captureMarkedWall": ReferenceReefClaritySetup.CaptureMarkedWall(request.scene); break;
                case "installWallArt": ReferenceReefWallArtSetup.Install(); break;
                case "verifyWallArt": ReferenceReefWallArtSetup.Verify(); break;
                case "captureWallArt": ReferenceReefWallArtSetup.Capture(); break;
                case "captureWallArtLive": ReferenceReefWallArtSetup.CaptureLive(); break;
                case "verifyPreviousWalls": ReferenceReefWallArtSetup.VerifyPreviousArtwork(); break;
                case "capturePreviousWallsLive": ReferenceReefWallArtSetup.CapturePreviousLive(); break;
                case "installWallClarity": ReferenceReefWallClaritySetup.Install(); break;
                case "verifyWallClarity": ReferenceReefWallClaritySetup.Verify(); break;
                case "captureWallClarityBefore": ReferenceReefWallClaritySetup.CaptureBefore(); break;
                case "captureWallClarityAfter": ReferenceReefWallClaritySetup.CaptureAfter(); break;
                case "captureWallClarityLive": ReferenceReefWallClaritySetup.CaptureLive(); break;
                case "verifyReefClarity": ReferenceReefClaritySetup.Verify(); break;
                case "captureReefClarityBefore": ReferenceReefClaritySetup.CaptureBefore(); break;
                case "captureReefClarityAfter": ReferenceReefClaritySetup.CaptureAfter(); break;
                case "verifyFishMotion": ReferenceReefFishMotionValidation.Verify(); break;
                case "sampleFishMotion": ReferenceReefFishLiveValidation.Start(); break;
                case "installFishPixels": FishPixelArtSetup.Install(); break;
                case "verifyFishPixels": FishPixelArtValidation.Verify(); break;
                case "previewFishPixels": FishPixelArtPreview.Capture(); break;
                case "installPlayerArt": RegrowthPlayerArtSetup.Install(); break;
                case "installPlayerCollision": RegrowthPlayerCollisionSetup.Install(); break;
                case "verifyPlayerCollision": RegrowthPlayerCollisionSetup.Verify(); break;
                case "validatePlayerArt": RegrowthPlayerArtSetup.Validate(); break;
                case "previewPlayerArt": RegrowthPlayerArtSetup.CapturePreview(); break;
                case "verifyPlayerArtRuntime": RegrowthPlayerArtSetup.VerifyRuntime(); break;
                case "capturePlayerArt": RegrowthPlayerArtSetup.CaptureGame(); break;
                case "verifyPlayerMotion": RegrowthPlayerMotionValidation.Verify(); break;
                case "capturePlayerMotion": RegrowthPlayerMotionValidation.Capture(); break;
                case "verifyPlayerGrowth": RegrowthPlayerGrowthValidation.Verify(); break;
                case "capturePlayerGrowth": RegrowthPlayerGrowthValidation.Capture(); break;
                case "installPrismShark": RegrowthPrismSharkSetup.Install(); break;
                case "validatePrismShark": RegrowthPrismSharkSetup.ValidateAssets(); break;
                case "verifyPrismShark": RegrowthPrismSharkValidation.Verify(); break;
                case "verifyEnemyVfx": RegrowthEnemyVfxValidation.Verify(); break;
                case "captureEnemyVfx": RegrowthEnemyVfxValidation.Capture(); break;
                case "capturePrismShark": RegrowthPrismSharkValidation.Capture(); break;
                case "installHealthBarUI": RegrowthHealthBarValidation.Install(); break;
                case "verifyHealthBarUI": RegrowthHealthBarValidation.Verify(); break;
                case "captureHealthBarUI": RegrowthHealthBarValidation.Capture(); break;
                case "verifyMelee": RegrowthMeleeValidation.Verify(); break;
                case "captureMelee": RegrowthMeleeValidation.Capture(); break;
                case "verifySkillVfx": RegrowthSkillVfxValidation.Verify(); break;
                case "verifyExpandedSkills": RegrowthAbilityExpansionValidation.Verify(); break;
                case "verifySkillAcquisition": RegrowthSkillAcquisitionValidation.Verify(); break;
                case "captureSkillAcquisition": RegrowthSkillAcquisitionValidation.Capture(); break;
                case "verifySkillCards": RegrowthSkillCardValidation.Verify(); break;
                case "verifyLocalization": RegrowthLocalizationValidation.Verify(); break;
                case "captureLocalization": RegrowthLocalizationValidation.Capture(); break;
                case "installSkillCardArt": RegrowthSkillCardValidation.InstallArtwork(); break;
                case "captureSkillCards": RegrowthSkillCardValidation.Capture(); break;
                case "captureExpandedSkills": RegrowthAbilityExpansionValidation.Capture(); break;
                case "captureSkillVfx": RegrowthSkillVfxValidation.Capture(); break;
                case "inspectReefAudio": ReefAudioSetup.Inspect(); break;
                case "installReefAudio": ReefAudioSetup.Install(); break;
                case "verifyReefAudio": ReefAudioSetup.Verify(); break;
                case "sampleReefAudio": ReefAudioValidation.RunLive(); break;
                case "verifyReplacedAudio": ReefAudioReplacementValidation.VerifyInstalled(); break;
                case "sampleReplacedAudio": ReefAudioReplacementValidation.RunLive(); break;
                case "sampleHitAudio": RegrowthHitAudioValidation.Run(); break;
                case "installCombatAudio": ReefAudioSetup.InstallCombat(); break;
                case "verifyCombatAudio": RegrowthCombatAudioValidation.Verify(); break;
                case "verifyAudioLimiter": RegrowthAudioMixSetup.Verify(); RegrowthAudioLimiterValidation.Verify(); break;
                case "installSkillMixer": RegrowthAudioMixSetup.Install(); break;
                case "sampleCombatAudio": RegrowthCombatAudioValidation.Sample(); break;
                case "installMonsterArt": RegrowthMonsterArtSetup.Install(); break;
                case "validateMonsterArt": RegrowthMonsterArtSetup.Validate(); break;
                case "previewMonsterArt": RegrowthMonsterArtSetup.Preview(); break;
                case "sampleMonsterArt": RegrowthMonsterArtValidation.RunLive(); break;
                case "captureMonsterGameplay": RegrowthMonsterArtValidation.CaptureGameplay(); break;
                case "installUpdatedRules": RegrowthRulesWorldSetup.Install(); break;
                case "validateUpdatedRules": RegrowthRulesWorldSetup.Validate(); break;
                case "sampleUpdatedRules": RegrowthRulesValidation.RunLive(); break;
                case "captureUpdatedRulesUI":
                    if (!EditorApplication.isPlaying)
                        throw new InvalidOperationException("Start gameplay before capturing the updated rules UI.");
                    Directory.CreateDirectory("Logs/RulesUpdate");
                    SelectedLevelArtSetup.ShowGame();
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/RulesUpdate/skills-screen.png"));
                    break;
                case "snapshotMonsterScene":
                    if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().path != "Assets/Scenes/Level.unity")
                        throw new InvalidOperationException("Snapshot the current Level outside Play mode.");
                    Directory.CreateDirectory("Logs/MonsterArt");
                    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), "Logs/MonsterArt/pending-scene.unity", true);
                    break;
                case "saveMonsterScene":
                    if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().path != "Assets/Scenes/Level.unity")
                        throw new InvalidOperationException("Save the current Level outside Play mode.");
                    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
                    break;
                case "togglePlayerArtMenu":
                    if (!EditorApplication.isPlaying)
                        throw new InvalidOperationException("Start gameplay before toggling the player menu.");
                    RegrowthGame playerGame = UnityEngine.Object.FindObjectOfType<RegrowthGame>();
                    if (playerGame == null) throw new InvalidOperationException("No active RegrowthGame.");
                    playerGame.ToggleMenu();
                    break;
                case "reloadPlayerArtScripts":
                    if (!EditorApplication.isPlaying)
                        throw new InvalidOperationException("Start gameplay before testing a live script reload.");
                    EditorUtility.RequestScriptReload();
                    break;
                case "openScene":
                    if (EditorApplication.isPlayingOrWillChangePlaymode)
                        throw new InvalidOperationException("Stop play mode before opening another scene.");
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                        if (SceneManager.GetSceneAt(i).isDirty)
                            throw new InvalidOperationException("Save scene changes in Unity before switching scenes.");
                    if (string.IsNullOrEmpty(request.scene) ||
                        !request.scene.StartsWith("Assets/", StringComparison.Ordinal) ||
                        request.scene.Contains("..") ||
                        !request.scene.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) ||
                        AssetDatabase.LoadAssetAtPath<SceneAsset>(request.scene) == null)
                        throw new ArgumentException("Provide an existing Assets/...unity scene path.");
                    EditorSceneManager.OpenScene(request.scene);
                    break;
                default: throw new ArgumentException("Unknown command: " + request.command);
            }
            response.success = true;
            response.message = "Accepted: " + request.command;
        }
        catch (Exception exception)
        {
            response.success = false;
            response.message = exception.Message;
        }
        // Preserve each completion when another chat submits a queued command
        // immediately after a long synchronous capture finishes.
        Guid responseId;
        if (Guid.TryParseExact(response.id, "N", out responseId))
            WriteJson("response-" + responseId.ToString("N") + ".json", response);
        WriteJson("response.json", response);
    }
}
