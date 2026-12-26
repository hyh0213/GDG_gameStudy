using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Yeeun.Player;
using Yeeun.Sonar;
using Object = UnityEngine.Object;

namespace DarkMaze.Mermaids.Editor
{
    public static class MermaidSetup
    {
        const string Folder = "Assets/Monsters/하윤형/Mermaid/";
        const string Model = Folder + "Mermaid.fbx";
        const string Prefab = Folder + "Mermaid.prefab";
        internal const string Game = "Assets/Scenes/MazeGameplay.unity";
        internal const string Test = "Assets/Scenes/하윤형/MermaidTest.unity";

        static void BuildPrefab()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.animationType = ModelImporterAnimationType.Generic;
            var clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.name = clip.takeName.Split('|').Last().Replace("M1_", "");
                clip.loopTime = clip.name == "Idle" || clip.name == "Crawl" || clip.name == "GrabHang";
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();

            var animation = AnimatorController.CreateAnimatorControllerAtPath(Folder + "Mermaid.controller");
            var machine = animation.layers[0].stateMachine;
            var takes = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().ToArray();
            int y = 0;
            foreach (string name in new[] { "Idle", "Crawl", "AttackClaw", "GrabStart", "GrabHang" })
            {
                var state = machine.AddState(name, new Vector3(300, y += 65, 0));
                state.motion = takes.Single(c => c.name == name);
                if (name == "Idle") machine.defaultState = state;
            }

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "MermaidEcho.shader");
            var skin = new Material(shader);
            AssetDatabase.CreateAsset(skin, Folder + "Echo.mat");
            var wet = new Material(shader) { renderQueue = 3000 };
            wet.SetFloat("_Wet", 1);
            wet.SetFloat("_Depth", 0);
            wet.SetFloat("_Dst", (float)BlendMode.One);
            wet.SetColor("_Tint", new Color(.15f, .82f, .97f));
            AssetDatabase.CreateAsset(wet, Folder + "Wet.mat");
            var root = new GameObject("Mermaid");
            root.AddComponent<SonarIgnore>();
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            model.transform.SetParent(root.transform, false);
            model.transform.localRotation = Quaternion.Euler(0, 180, 0);
            model.transform.localPosition = Vector3.up * .033f;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterials = Enumerable.Repeat(skin, renderer.sharedMaterials.Length).ToArray();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (renderer is SkinnedMeshRenderer mesh) mesh.updateWhenOffscreen = true;
            }
            if (!model.TryGetComponent<Animator>(out var animator)) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = animation;
            animator.applyRootMotion = false;
            var voice = root.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1;
            voice.dopplerLevel = 0;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 1.2f;
            voice.maxDistance = 13;
            var ai = root.AddComponent<MermaidAI>();
            ai.rig = animator;

            var trace = new GameObject("Wet trace");
            trace.transform.SetParent(root.transform, false);
            trace.transform.localPosition = new Vector3(0, .018f, -.38f);
            trace.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var trail = trace.AddComponent<TrailRenderer>();
            trail.alignment = LineAlignment.TransformZ;
            trail.minVertexDistance = .09f;
            trail.widthMultiplier = .42f;
            trail.time = 7;
            trail.startColor = Color.white;
            trail.endColor = Color.clear;
            trail.sharedMaterial = wet;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            if (!PrefabUtility.SaveAsPrefabAsset(root, Prefab)) throw new Exception("Prefab save failed");
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
        }

        static void Install(bool personal)
        {
            var scene = EditorSceneManager.OpenScene(Game);
            var preview = scene.GetRootGameObjects().Single(o => o.name == "Mermaid");
            if (preview.GetComponent<MermaidAI>() || !preview.transform.Find("Mermaid Preview Light"))
                throw new Exception("Unexpected preview. Refusing to replace it.");
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab), scene);
            obj.transform.SetPositionAndRotation(new Vector3(2, 0, 1.6f), Quaternion.Euler(0, 205, 0));
            var ai = obj.GetComponent<MermaidAI>();
            ai.player = Object.FindAnyObjectByType<MazePlayerController>();
            ai.patrol = new[] { new Vector3(-2, 0, 1.6f), new Vector3(0, 0, 0),
                new Vector3(14, 0, 0), new Vector3(17, 0, 2), new Vector3(15, 0, -2), new Vector3(2, 0, 0) };
            PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(ai);
            Object.DestroyImmediate(preview);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, personal ? Test : Game, personal))
                throw new Exception("Scene save failed");
            Debug.Log("MERMAID saved " + (personal ? Test : Game));
        }

        public static void Prepare()
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)) BuildPrefab();
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(Test)) Install(true);
            MermaidChecks.Run(Test);
        }

        public static void Integrate()
        {
            Install(false);
            MermaidChecks.Run(Game);
        }
    }
}
