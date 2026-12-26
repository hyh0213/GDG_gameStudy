using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Yeeun.GasMask;
using Yeeun.Player;
using Yeeun.Sonar;
using Object = UnityEngine.Object;

namespace DarkMaze.Mermaids.Editor
{
    [InitializeOnLoad]
    public static class MermaidChecks
    {
        const string Key = "DarkMaze.Mermaid.Batch";
        static IEnumerator checks;
        static double deadline;
        static float next;

        static MermaidChecks()
        {
            if (!Application.isBatchMode) return;
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    checks = SessionState.GetBool(Key + "Preview", false) ? Capture() : Scenario();
                    deadline = EditorApplication.timeSinceStartup + 100;
                    EditorApplication.update += Tick;
                }
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.EraseBool(Key);
                    SessionState.EraseBool(Key + "Preview");
                    EditorApplication.Exit(SessionState.GetInt(Key + "Result", 1));
                }
            };
        }

        internal static void Run(string path)
        {
            EditorSceneManager.OpenScene(path);
            SessionState.SetInt(Key + "Result", 1);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        public static void Verify() => Run(MermaidSetup.Test);
        public static void VerifyGame() => Run(MermaidSetup.Game);

        public static void Preview()
        {
            SessionState.SetBool(Key + "Preview", true);
            Run(MermaidSetup.Game);
        }

        static IEnumerator Capture()
        {
            yield return .2f;
            var ai = Object.FindAnyObjectByType<MermaidAI>();
            var player = ai.player;
            player.ReadPlayerInput = false;
            var sonar = player.GetComponent<SonarDevice>();
            sonar.ReadPlayerInput = false;
            var camera = player.viewCamera;
            void Frame(string title)
            {
                camera.transform.LookAt(ai.transform.position + Vector3.up * .49f);
                var previous = RenderTexture.active;
                var target = RenderTexture.GetTemporary(1120, 630, 24, RenderTextureFormat.ARGB32);
                var image = new Texture2D(1120, 630, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1120, 630), 0, 0);
                System.IO.File.WriteAllBytes("Logs/Mermaid-" + title + ".png", image.EncodeToPNG());
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
            Frame("Silent");
            Expect(sonar.TryPulse(), "first pulse");
            yield return .42f;
            Frame("Listen");
            yield return 1.35f;
            Expect(ai.State == MermaidAI.Mode.Pursue, "pursuing pulse");
            Expect(sonar.TryPulse(), "second pulse");
            yield return .28f;
            Frame("Crawl");
            while (ai.State != MermaidAI.Mode.Claw) yield return .01f;
            yield return .29f;
            Frame("Claw");
            Expect(!ShaderUtil.ShaderHasError(ai.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial.shader), "echo shader");
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Play test timed out");
                if (Time.timeScale > 0 && Time.time < next) return;
                if (checks.MoveNext()) { next = Time.time + (float)checks.Current; return; }
                Debug.Log("MERMAID PASS");
                SessionState.SetInt(Key + "Result", 0);
            }
            catch (Exception ex) { Debug.LogException(ex); }
            EditorApplication.update -= Tick;
            Time.timeScale = 1f;
            EditorApplication.ExitPlaymode();
        }

        static void Expect(bool condition, string note)
        {
            if (!condition) throw new Exception("MERMAID FAIL " + note);
            Debug.Log("MERMAID OK " + note);
        }

        static IEnumerator Scenario()
        {
            yield return .2f;
            var ai = Object.FindAnyObjectByType<MermaidAI>();
            Expect(ai && ai.player && ai.rig && ai.patrol.Length == 6, "scene references");
            var player = ai.player;
            var health = player.GetComponent<PlayerHealth>();
            var sonar = player.GetComponent<SonarDevice>();
            var trail = ai.GetComponentInChildren<TrailRenderer>();
            player.ReadPlayerInput = sonar.ReadPlayerInput = false;
            Time.timeScale = 2;
            Vector3 spawn = ai.transform.position;
            yield return 2.4f;
            Expect(ai.State == MermaidAI.Mode.Patrol && ai.transform.position != spawn, "patrol");
            Expect(trail.positionCount > 1 && ai.rig.GetCurrentAnimatorStateInfo(0).IsName("Crawl"), "crawl and wet trace");
            player.Teleport(new Vector3(7, .05f, 0));
            FootstepNoise.Emit(player, player.transform.position, player.walkHearingRadius, false);
            Expect(ai.HeardCount == 0, "distant walk ignored");
            FootstepNoise.Emit(player, player.transform.position, player.runHearingRadius, true);
            Expect(ai.State == MermaidAI.Mode.Listen && ai.HeardCount == 1, "run heard");
            player.Teleport(new Vector3(-2, .05f, -2));
            yield return .75f;
            Expect(ai.State == MermaidAI.Mode.Pursue && ai.LastHeard.x == 7, "last heard, no tracking");
            yield return 4.4f;
            Expect(ai.transform.position.x > 5 && health.Current == 100, "route through corridor");
            Expect(sonar.TryPulse() && ai.HeardCount == 2, "sonar signal");
            Expect(!sonar.TryPulse() && ai.HeardCount == 2, "denied sonar silent");
            player.Teleport(new Vector3(16, .05f, 1));
            yield return 6.5f;
            Expect(ai.State == MermaidAI.Mode.Search, "search after losing player: " + ai.State + ai.transform.position);
            yield return 5f;
            Expect(ai.State == MermaidAI.Mode.Patrol || ai.State == MermaidAI.Mode.Idle, "patrol resumes");

            ai.transform.SetPositionAndRotation(new Vector3(0, 0, 3.35f), Quaternion.identity);
            player.Teleport(new Vector3(0, .05f, 4.45f));
            Physics.SyncTransforms();
            FootstepNoise.Emit(player, player.transform.position, 4, false);
            yield return 1.45f;
            Expect(health.Current == 100 && ai.transform.position.z < 3.8f, "no wall hit or tunnelling");
            ai.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            player.Teleport(new Vector3(0, .05f, 1));
            FootstepNoise.Emit(player, player.transform.position, 4, false);
            float limit = Time.time + 1.2f;
            while (ai.State != MermaidAI.Mode.Claw && Time.time < limit) yield return .02f;
            yield return .18f;
            Expect(ai.State == MermaidAI.Mode.Claw && health.Current == 100, "telegraph: " + ai.State);
            Time.timeScale = 0;
            FootstepNoise.Emit(player, player.transform.position, 4, false);
            yield return 0f;
            Expect(ai.State == MermaidAI.Mode.Claw && health.Current == 100 && ai.HeardCount == 4, "pause");
            Time.timeScale = 2;
            player.Teleport(new Vector3(0, .05f, -2));
            yield return 1f;
            Expect(health.Current == 100, "dodge");
            player.Teleport(new Vector3(0, .05f, 1));
            yield return 2f;
            Expect(health.Current == 75, "single claw hit: " + health.Current);
            limit = Time.time + 4;
            while (ai.State != MermaidAI.Mode.Hold && Time.time < limit) yield return .02f;
            Expect(ai.State == MermaidAI.Mode.Hold, "follow-up grip: " + ai.State);
            player.Teleport(new Vector3(2, .05f, -2));
            yield return .35f;
            Expect(ai.State == MermaidAI.Mode.Recover && health.Current == 75, "break grip");
            player.Teleport(new Vector3(0, .05f, 1));
            limit = Time.time + 7.5f;
            while (health.Current > 20 && Time.time < limit) yield return .05f;
            Expect(health.Current == 20, "claw and two grip ticks: " + health.Current);
            float until = Time.time + 5;
            while (!health.IsDead && Time.time < until) yield return .05f;
            Expect(health.IsDead && !player.enabled, "game over");
        }
    }
}
