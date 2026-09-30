using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Observes existing live fish without moving actors or advancing physics.</summary>
public static class ReferenceReefFishLiveValidation
{
    private const string Output = "ArtDirection/fish-motion-fix-v01/live-validation.txt";
    private const float Duration = 12f;
    private const float RapidFlipWindow = 0.12f;
    private const float SignDeadZone = 0.01f;
    private static readonly List<Track> Tracks = new List<Track>();
    private static readonly List<string> Events = new List<string>();
    private static Collider2D[] playerShapes;
    private static float started, previousSample, largestGap;
    private static float frameTimeTotal, frameTimeMax, unscaledFrameTimeTotal, unscaledFrameTimeMax;
    private static double wallStarted;
    private static int lastFrame, samples, largeGaps, skippedFrames;
    private static string scene;
    public static bool Running { get; private set; }

    private sealed class Track
    {
        public ReferenceReefSwimmer swimmer;
        public Rigidbody2D body;
        public EatableMovement food;
        public Collider2D[] shapes;
        public string name;
        public Vector2 previousPosition;
        public float previousHealth, excludedUntil, lastFlip = float.NegativeInfinity;
        public int previousSign, eligibleIntervals, excludedSamples, flips, rapidFlips, teleports;
        public bool previousEligible;
        public float maxStep, maxSpeed;
    }

    [MenuItem("Tools/Codex/Reference Reef/Observe Live Fish For 12 Seconds")]
    public static void Start()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            throw new InvalidOperationException("Live fish observation requires unpaused Play Mode.");
        if (Running)
            throw new InvalidOperationException("Live fish observation is already running.");
        Tracks.Clear();
        Events.Clear();
        started = previousSample = Time.time;
        wallStarted = EditorApplication.timeSinceStartup;
        largestGap = 0f;
        frameTimeTotal = frameTimeMax = unscaledFrameTimeTotal = unscaledFrameTimeMax = 0f;
        samples = largeGaps = skippedFrames = 0;
        lastFrame = -1;
        scene = SceneManager.GetActiveScene().path;
        var player = UnityEngine.Object.FindObjectOfType<StoryMovement>();
        playerShapes = player != null ? player.GetComponentsInChildren<Collider2D>() : new Collider2D[0];
        foreach (var swimmer in UnityEngine.Object.FindObjectsOfType<ReferenceReefSwimmer>())
        {
            var body = swimmer.GetComponent<Rigidbody2D>();
            var food = swimmer.GetComponent<EatableMovement>();
            Tracks.Add(new Track {
                swimmer = swimmer, body = body, food = food,
                shapes = swimmer.GetComponentsInChildren<Collider2D>(), name = swimmer.name,
                previousPosition = body != null ? body.position : (Vector2)swimmer.transform.position,
                previousHealth = food != null && food.health != null ? food.health.currentHealth : 0f,
                // Avoid attributing a knockback already underway at Start to swimming.
                excludedUntil = started + 0.4f
            });
        }
        if (Tracks.Count == 0)
            throw new InvalidOperationException("No live ReferenceReefSwimmer objects found.");
        Running = true;
        EditorApplication.update += Update;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReload;
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, "RUNNING: read-only live fish observation; awaiting 12 game seconds.\n");
    }

    private static void Update()
    {
        if (!Running) return;
        if (!EditorApplication.isPlaying || EditorApplication.isPaused)
        {
            Finish("Play Mode stopped or paused before observation completed.");
            return;
        }
        if (EditorApplication.timeSinceStartup - wallStarted > 45)
        {
            Finish("45-second wall-clock timeout; insufficient game-time progress.");
            return;
        }
        if (lastFrame == Time.frameCount) return;
        if (lastFrame >= 0) skippedFrames += Mathf.Max(0, Time.frameCount - lastFrame - 1);
        lastFrame = Time.frameCount;
        float now = Time.time;
        float delta = now - previousSample;
        if (delta <= 0f) return;
        previousSample = now;
        samples++;
        frameTimeTotal += Time.deltaTime;
        frameTimeMax = Mathf.Max(frameTimeMax, Time.deltaTime);
        unscaledFrameTimeTotal += Time.unscaledDeltaTime;
        unscaledFrameTimeMax = Mathf.Max(unscaledFrameTimeMax, Time.unscaledDeltaTime);
        largestGap = Mathf.Max(largestGap, delta);
        if (delta >= RapidFlipWindow) largeGaps++;

        foreach (var track in Tracks)
        {
            bool exists = track.swimmer != null && track.swimmer.isActiveAndEnabled &&
                track.body != null && track.food != null;
            float health = exists && track.food.health != null ? track.food.health.currentHealth : 0f;
            if (health < track.previousHealth) track.excludedUntil = now + 0.4f;
            track.previousHealth = health;
            bool touchingPlayer = exists && TouchesPlayer(track.shapes);
            if (touchingPlayer) track.excludedUntil = now + 0.4f;
            bool eligible = exists && health > 0f && now >= track.excludedUntil &&
                !touchingPlayer && track.food.animator != null;
            Vector2 position = track.body != null ? track.body.position : track.previousPosition;
            if (eligible && track.previousEligible)
            {
                track.eligibleIntervals++;
                float step = Vector2.Distance(position, track.previousPosition);
                track.maxStep = Mathf.Max(track.maxStep, step);
                track.maxSpeed = Mathf.Max(track.maxSpeed, step / delta);
                // Generous enough for fixed-step/render-step timing differences,
                // but flags an unexplained large jump outside hurt/contact windows.
                float limit = Mathf.Max(0.75f, track.swimmer.swimSpeed * 1.7f * delta * 3f);
                if (step > limit)
                {
                    track.teleports++;
                    AddEvent(track.name + " displacement=" + step.ToString("F3") +
                        " limit=" + limit.ToString("F3") + " dt=" + delta.ToString("F4"), now);
                }
            }
            if (eligible && delta < RapidFlipWindow)
            {
                float horizontal = track.food.animator.GetFloat("Horizontal");
                int sign = horizontal > SignDeadZone ? 1 : horizontal < -SignDeadZone ? -1 : 0;
                if (sign != 0)
                {
                    if (track.previousSign != 0 && sign != track.previousSign)
                    {
                        track.flips++;
                        if (now - track.lastFlip < RapidFlipWindow)
                        {
                            track.rapidFlips++;
                            AddEvent(track.name + " repeated sign reversal after " +
                                (now - track.lastFlip).ToString("F4") + "s", now);
                        }
                        track.lastFlip = now;
                    }
                    track.previousSign = sign;
                }
            }
            else
            {
                track.previousSign = 0;
                track.lastFlip = float.NegativeInfinity;
            }
            if (!eligible) track.excludedSamples++;
            track.previousPosition = position;
            track.previousEligible = eligible;
        }
        if (now - started >= Duration) Finish(null);
    }

    private static bool TouchesPlayer(Collider2D[] shapes)
    {
        foreach (var shape in shapes)
            if (shape != null && shape.enabled && !shape.isTrigger)
                foreach (var playerShape in playerShapes)
                    if (playerShape != null && playerShape.enabled && !playerShape.isTrigger &&
                        shape.IsTouching(playerShape)) return true;
        return false;
    }

    private static void AddEvent(string detail, float now)
    {
        if (Events.Count < 60) Events.Add((now - started).ToString("F3") + "s: " + detail);
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (Running && state == PlayModeStateChange.ExitingPlayMode) Finish("Play Mode ended.");
    }

    private static void OnBeforeReload() { if (Running) Finish("Assembly reload interrupted observation."); }

    private static void Finish(string interruption)
    {
        Running = false;
        EditorApplication.update -= Update;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeReload;
        int flips = 0, rapid = 0, teleports = 0, eligible = 0, underObserved = 0;
        var report = new StringBuilder("Live fish motion observation - " + DateTime.UtcNow.ToString("o") + "\n");
        report.AppendLine("Scene: " + scene);
        report.AppendLine("Read-only: existing actors, Rigidbody2D.position and Animator Horizontal; no input, state writes, physics stepping or teleports.");
        report.AppendLine("Game seconds=" + (previousSample - started).ToString("F3") + "; samples=" + samples +
            "; NPC count=" + Tracks.Count + "; max sample gap=" + largestGap.ToString("F4") +
            "s; gaps >= 0.12s=" + largeGaps);
        report.AppendLine("Observed gameplay Time.deltaTime: average=" +
            (samples > 0 ? frameTimeTotal / samples * 1000f : 0f).ToString("F3") +
            "ms; maximum=" + (frameTimeMax * 1000f).ToString("F3") + "ms. Observed Time.unscaledDeltaTime: average=" +
            (samples > 0 ? unscaledFrameTimeTotal / samples * 1000f : 0f).ToString("F3") +
            "ms; maximum=" + (unscaledFrameTimeMax * 1000f).ToString("F3") +
            "ms; rendered frames skipped by editor observer=" + skippedFrames + ". No FPS pass/fail threshold is imposed.");
        report.AppendLine("Checks: successive nonzero Horizontal sign reversals < 0.12s (sign dead zone 0.01); unexplained displacement > max(0.75 units, 3 * flee speed * sample dt).");
        report.AppendLine("Exclusions: inactive/dead/missing actors, absent animator, player contact and 0.4s after health loss/contact/start. These exclusions are not claimed as tested swimming.");
        foreach (var track in Tracks)
        {
            flips += track.flips; rapid += track.rapidFlips; teleports += track.teleports;
            eligible += track.eligibleIntervals;
            if (track.eligibleIntervals < 20) underObserved++;
            report.AppendLine(track.name + ": eligible intervals=" + track.eligibleIntervals +
                "; excluded samples=" + track.excludedSamples + "; sign flips=" + track.flips +
                "; rapid repeated flips=" + track.rapidFlips + "; large jumps=" + track.teleports +
                "; max step=" + track.maxStep.ToString("F4") + "; max sampled speed=" + track.maxSpeed.ToString("F3"));
        }
        report.AppendLine("Totals: eligible intervals=" + eligible + "; sign flips=" + flips +
            "; rapid repeated flips=" + rapid + "; large jumps=" + teleports);
        foreach (string detail in Events) report.AppendLine("EVENT " + detail);
        // Marine-life additions share this controller (including shrimp). Observe the
        // actual complete population, rather than hard-coding the original fish count.
        int activePopulation = UnityEngine.Object.FindObjectsOfType<ReferenceReefSwimmer>().Length;
        bool coverage = interruption == null && Tracks.Count > 0 && activePopulation == Tracks.Count && playerShapes.Length > 0 &&
            underObserved == 0 && largeGaps == 0;
        string result = rapid > 0 || teleports > 0 ? "FAIL: observed motion anomalies." :
            coverage ? "PASS: no threshold violations during the observed eligible intervals." :
            "INCOMPLETE: no threshold violations observed, but full coverage was not established.";
        report.AppendLine(result);
        if (interruption != null) report.AppendLine("Interruption: " + interruption);
        if (!coverage) report.AppendLine("Coverage details: starting NPCs=" + Tracks.Count + "; ending NPCs=" + activePopulation + "; under-observed actors=" +
            underObserved + "; player colliders=" + playerShapes.Length + "; long sampling gaps=" + largeGaps);
        report.AppendLine("This sampled observation does not replace visual review or prove all future motion is jitter-free.");
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, report.ToString());
        Debug.Log("Live reef fish observation finished: " + result + " Report: " + Output);
    }
}
