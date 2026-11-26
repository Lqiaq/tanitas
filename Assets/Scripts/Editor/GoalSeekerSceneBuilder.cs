using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;

/// <summary>
/// Menu: Tools > GoalSeeker > Build Scene
/// Egy kattintassal letrehozza a teljes jelenetet: tagek, anyagok, TrainingArea prefab,
/// 12 parhuzamos peldany, kamera, es elmenti Assets/Scenes/GoalSeeker.unity neven.
/// Ujrafuttathato: a regi prefabot es jelenetet felulirja.
/// </summary>
public static class GoalSeekerSceneBuilder
{
    const int AreaCount = 12;          // parhuzamos kornyezetek szama
    const int AreasPerRow = 4;
    const float AreaSpacing = 26f;
    const float ArenaHalfSize = 10f;   // a jatekter 20x20

    static readonly string[] Tags = { "Wall", "Obstacle", "Target" };

    [MenuItem("Tools/GoalSeeker/Build Scene")]
    public static void BuildScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    /// <summary>Parancssorbol: Unity.exe -batchmode -executeMethod GoalSeekerSceneBuilder.BuildSceneBatch -quit</summary>
    public static void BuildSceneBatch() => Build();

    static void Build()
    {
        foreach (var tag in Tags) EnsureTag(tag);
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets", "Scenes");

        var mats = new Dictionary<string, Material>
        {
            { "Floor",    MakeMaterial("Floor",    new Color(0.80f, 0.80f, 0.80f)) },
            { "Wall",     MakeMaterial("Wall",     new Color(0.35f, 0.35f, 0.40f)) },
            { "Agent",    MakeMaterial("Agent",    new Color(0.15f, 0.40f, 0.95f)) },
            { "Target",   MakeMaterial("Target",   new Color(0.15f, 0.85f, 0.25f)) },
            { "Obstacle", MakeMaterial("Obstacle", new Color(0.55f, 0.55f, 0.55f)) },
            { "Moving",   MakeMaterial("Moving",   new Color(0.90f, 0.20f, 0.15f)) },
        };

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // --- TrainingArea prefab ---
        GameObject area = BuildTrainingArea(mats);
        const string prefabPath = "Assets/Prefabs/TrainingArea.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(area, prefabPath);
        Object.DestroyImmediate(area);

        // --- Parhuzamos peldanyok racsban ---
        int rows = Mathf.CeilToInt(AreaCount / (float)AreasPerRow);
        for (int i = 0; i < AreaCount; i++)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            int col = i % AreasPerRow, row = i / AreasPerRow;
            instance.transform.position = new Vector3(col * AreaSpacing, 0f, row * AreaSpacing);
            instance.name = $"TrainingArea_{i:00}";
        }

        // --- Kamera: felulrol, ferden az egesz racsra ---
        var cam = Camera.main;
        if (cam != null)
        {
            Vector3 center = new Vector3((AreasPerRow - 1) * AreaSpacing / 2f, 0f, (rows - 1) * AreaSpacing / 2f);
            cam.transform.position = center + new Vector3(0f, 75f, -55f);
            cam.transform.LookAt(center);
            cam.farClipPlane = 500f;
        }

        string scenePath = "Assets/Scenes/GoalSeeker.unity";
        EditorSceneManager.SaveScene(scene, scenePath);
        AddSceneToBuildSettings(scenePath);
        Debug.Log($"GoalSeeker jelenet kesz: {scenePath} ({AreaCount} TrainingArea).");
    }

    static GameObject BuildTrainingArea(Dictionary<string, Material> mats)
    {
        var area = new GameObject("TrainingArea");

        // Padlo
        Cube("Floor", area.transform, new Vector3(0f, -0.05f, 0f),
                         new Vector3(ArenaHalfSize * 2f, 0.1f, ArenaHalfSize * 2f), mats["Floor"]);

        // Falak
        float w = ArenaHalfSize + 0.5f, len = ArenaHalfSize * 2f + 2f;
        Cube("Wall_N", area.transform, new Vector3(0f, 1f, w), new Vector3(len, 2f, 1f), mats["Wall"], "Wall");
        Cube("Wall_S", area.transform, new Vector3(0f, 1f, -w), new Vector3(len, 2f, 1f), mats["Wall"], "Wall");
        Cube("Wall_E", area.transform, new Vector3(w, 1f, 0f), new Vector3(1f, 2f, len), mats["Wall"], "Wall");
        Cube("Wall_W", area.transform, new Vector3(-w, 1f, 0f), new Vector3(1f, 2f, len), mats["Wall"], "Wall");

        // Cel (trigger)
        var target = Cube("Target", area.transform, new Vector3(0f, 0.5f, 5f), Vector3.one, mats["Target"], "Target");
        target.GetComponent<Collider>().isTrigger = true;

        // Statikus akadalyok
        var obstacles = new Transform[3];
        for (int i = 0; i < obstacles.Length; i++)
            obstacles[i] = Cube($"Obstacle_{i}", area.transform, new Vector3(-5f + 5f * i, 1f, -3f),
                                new Vector3(2f, 2f, 2f), mats["Obstacle"], "Obstacle").transform;

        // Mozgo akadaly
        var moving = Cube("MovingObstacle", area.transform, new Vector3(0f, 1f, 0f),
                          new Vector3(1.5f, 2f, 1.5f), mats["Moving"], "Obstacle");
        var movingRb = moving.AddComponent<Rigidbody>();
        movingRb.isKinematic = true;
        movingRb.interpolation = RigidbodyInterpolation.Interpolate;
        var movingObstacle = moving.AddComponent<MovingObstacle>();

        // Agens
        var agentGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        agentGo.name = "Agent";
        agentGo.transform.SetParent(area.transform, false);
        agentGo.transform.localPosition = new Vector3(0f, 1f, -7f);
        agentGo.GetComponent<Renderer>().sharedMaterial = mats["Agent"];

        // "Orr", hogy latszodjon merre nez (collider nelkul)
        var nose = Cube("Nose", agentGo.transform, new Vector3(0f, 0.5f, 0.5f),
                        new Vector3(0.3f, 0.3f, 0.4f), mats["Wall"]);
        Object.DestroyImmediate(nose.GetComponent<Collider>());

        var rb = agentGo.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        // Behavior Parameters + Agent
        var bp = agentGo.AddComponent<BehaviorParameters>();
        var agent = agentGo.AddComponent<GoalSeekerAgent>();
        agent.target = target.transform;
        agent.staticObstacles = obstacles;
        agent.movingObstacle = movingObstacle;
        agent.MaxStep = 1000;

        bp.BehaviorName = "GoalSeeker";
        bp.BrainParameters.VectorObservationSize = 6;
        bp.BrainParameters.NumStackedVectorObservations = 1;
        bp.BrainParameters.ActionSpec = ActionSpec.MakeContinuous(3);
        bp.BehaviorType = BehaviorType.Default;

        var dr = agentGo.AddComponent<DecisionRequester>();
        dr.DecisionPeriod = 5;
        dr.TakeActionsBetweenDecisions = true;

        // Szenzor: 11 sugar, 180 fokos latoszog
        var ray = agentGo.AddComponent<RayPerceptionSensorComponent3D>();
        ray.SensorName = "RaySensor";
        ray.DetectableTags = new List<string>(Tags);
        ray.RaysPerDirection = 5;
        ray.MaxRayDegrees = 90f;
        ray.RayLength = 20f;
        ray.SphereCastRadius = 0.5f;
        ray.StartVerticalOffset = 0f;
        ray.EndVerticalOffset = 0f;

        return area;
    }

    static GameObject Cube(string name, Transform parent, Vector3 localPos, Vector3 scale,
                           Material mat, string tag = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        if (tag != null) go.tag = tag;
        return go;
    }

    static Material MakeMaterial(string name, Color color)
    {
        string path = $"Assets/Materials/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) { existing.color = color; return existing; }

        // Az aktualis render pipeline alapanyagabol indulunk (Built-in vagy URP egyarant mukodik)
        var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var mat = new Material(temp.GetComponent<Renderer>().sharedMaterial) { color = color };
        Object.DestroyImmediate(temp);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static void EnsureTag(string tag)
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var tags = tagManager.FindProperty("tags");
        for (int i = 0; i < tags.arraySize; i++)
            if (tags.GetArrayElementAtIndex(i).stringValue == tag) return;
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
        tagManager.ApplyModifiedPropertiesWithoutUndo();
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            AssetDatabase.CreateFolder(parent, name);
    }

    static void AddSceneToBuildSettings(string path)
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (scenes.Exists(s => s.path == path)) return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
