using System.Collections.Generic;
using Game.AI;
using Game.Events;
using Game.Gameplay;
using Game.Interaction;
using Game.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.ProBuilder;
using UnityEngine.SceneManagement;

namespace Game.Editor
{
    public static class LevelBlockoutBuilder
    {
        public const string OutputScenePath = "Assets/Scenes/LevelBlockout.unity";
        private const string LatihanScenePath = "Assets/Scenes/Latihan.unity";
        private const string MaterialFolder = "Assets/Materials/Blockout";
        private const string KeyPrefabPath = "Assets/Prefabs/Item_KunciPintu.prefab";
        private const string BatteryPrefabPath = "Assets/Game/Resources/Art Passes/Props/Battery/Prefabs/Battery.prefab";
        private const string KuntiPrefabPath = "Assets/Game/Resources/Characters/Ghosts/Kunti/Prefabs/Kunti.prefab";
        private const string ChildGhostPrefabPath = "Assets/Game/Resources/Characters/Ghosts/Lady Ghost/GhostDaughter.prefab";
        private const string HighlightGhostPrefabPath = "Assets/Game/Resources/Characters/Ghosts/Cursed Priest/Prefab/Priest.prefab";
        private const string PlayerCaughtEventPath = "Assets/ScriptableObjects/Events/OnPlayerCaught.asset";

        private const float T = 0.3f;          // Ketebalan dinding
        private const float H = T * 0.5f;      // Setengah ketebalan dinding untuk sambungan sudut presisi
        private const float Slab = 0.4f;       // Ketebalan plat lantai / plafon
        private const float ClearH = 3.6f;     // Tinggi bersih lantai ke plafon (ClearH + Slab = 4.0m)
        private const float DoorW = 1.6f;
        private const float DoorH = 2.5f;

        private const float BasementY = -4.0f;
        private const float FirstY = 0.0f;
        private const float SecondY = 4.0f;

        [MenuItem("Tools/Level Design/1. Build ProBuilder Blockout (3 Floors)")]
        public static void BuildBlockoutOnly()
        {
            var mats = EnsureBlockoutMaterials();

            // Jika scene LevelBlockout sudah ada, buka dan hanya perbarui node Level_Blockout
            // agar objek tambahan buatan pengguna di scene tidak pernah ikut terhapus.
            Scene scene;
            if (System.IO.File.Exists(OutputScenePath))
            {
                scene = EditorSceneManager.OpenScene(OutputScenePath, OpenSceneMode.Single);
                var oldBlockout = GameObject.Find("Level_Blockout");
                if (oldBlockout != null) Object.DestroyImmediate(oldBlockout);
            }
            else
            {
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
            SceneManager.SetActiveScene(scene);

            var levelRoot = new GameObject("Level_Blockout");
            var created = new List<(string name, Bounds bounds)>();

            BuildFirstFloor(levelRoot.transform, mats, created);
            BuildSecondFloor(levelRoot.transform, mats, created);
            BuildBasement(levelRoot.transform, mats, created);
            BuildStairs(levelRoot.transform, mats, created);
            EnsureDirectionalLight();

            int overlaps = AuditOverlaps(created);

            EditorSceneManager.SaveScene(scene, OutputScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LevelBlockoutBuilder] Blockout selesai ({created.Count} ProBuilder blocks, overlaps={overlaps}) di: {OutputScenePath}");
        }

        [MenuItem("Tools/Level Design/2. Setup Playtest (Player & Interactables)")]
        public static void SetupPlaytestStage()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != OutputScenePath)
            {
                scene = EditorSceneManager.OpenScene(OutputScenePath, OpenSceneMode.Single);
            }

            // Bersihkan semua Point Light tambahan agar hanya tersisa Directional Light sesuai tugas
            RemoveExtraPointLights();

            // Hapus instance lama khusus Tahap 3 bila dijalankan ulang (tidak menyentuh Level_Blockout)
            DestroyRootIfExists(scene, "Player");
            DestroyRootIfExists(scene, "UI");
            DestroyRootIfExists(scene, "HUDCanvas");
            DestroyRootIfExists(scene, "Global Volume");
            DestroyRootIfExists(scene, "Interactables");

            var latihan = EditorSceneManager.OpenScene(LatihanScenePath, OpenSceneMode.Additive);

            var player = CloneFromScene(latihan, "Player", scene);
            var ui = CloneFromScene(latihan, "UI", scene);
            var hud = CloneFromScene(latihan, "HUDCanvas", scene);
            CloneFromScene(latihan, "Global Volume", scene);

            var doorRotTemplate = FindRoot(latihan, "Door_Rotating");
            var doorSlideTemplate = FindRoot(latihan, "Door_Sliding");
            var doorLockedTemplate = FindRoot(latihan, "Door_Locked");
            var closetTemplate = FindRoot(latihan, "Closet_Locker");

            // Posisikan Player di Hall 1st Floor menghadap Timur, stepOffset cukup untuk tangga ProBuilder (0.25m/step)
            if (player != null)
            {
                var cc = player.GetComponent<CharacterController>();
                if (cc != null)
                {
                    cc.enabled = false;
                    cc.stepOffset = 0.4f;
                }
                player.transform.SetPositionAndRotation(new Vector3(2f, FirstY + 1.05f, 7f), Quaternion.Euler(0f, 90f, 0f));
                if (cc != null) cc.enabled = true;
            }

            // Hubungkan ulang referensi UI & HUD ke Player baru, dan kosongkan SFX sesuai permintaan (no SFX)
            if (ui != null && player != null)
            {
                var staminaUi = ui.GetComponentInChildren<StaminaBarUI>(true);
                var stamina = player.GetComponent<PlayerStamina>();
                if (staminaUi != null && stamina != null) SetObjectField(staminaUi, "_stamina", stamina);
            }

            if (hud != null && player != null)
            {
                var promptUi = hud.GetComponentInChildren<InteractPromptUI>(true);
                var invUi = hud.GetComponentInChildren<InventoryUI>(true);
                var gameOverUi = hud.GetComponentInChildren<GameOverUI>(true);

                var detector = player.GetComponent<InteractDetector>();
                var inventory = player.GetComponent<Inventory>();
                if (promptUi != null && detector != null) SetObjectField(promptUi, "_detector", detector);
                if (invUi != null && inventory != null) SetObjectField(invUi, "_inventory", inventory);

                if (gameOverUi != null)
                {
                    SetObjectField(gameOverUi, "_gameOverClip", null);
                    var disableList = new List<Behaviour>();
                    AddIfPresent<PlayerMovement>(player, disableList);
                    AddIfPresent<PlayerLook>(player, disableList);
                    AddIfPresent<InteractDetector>(player, disableList);
                    AddIfPresent<FlashlightController>(player, disableList);
                    SetObjectArrayField(gameOverUi, "_disableOnGameOver", disableList.ToArray());
                }
                MuteAudioSources(hud);
            }

            BuildInteractables(doorRotTemplate, doorSlideTemplate, doorLockedTemplate, closetTemplate);

            EditorSceneManager.CloseScene(latihan, true);
            SceneManager.SetActiveScene(scene);
            EditorSceneManager.SaveScene(scene, OutputScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[LevelBlockoutBuilder] Tahap 3 (Player + Interactables tanpa SFX) selesai di: " + OutputScenePath);
        }

        [MenuItem("Tools/Level Design/3. Setup AI Ghosts & Bake NavMesh")]
        public static void SetupGhostsAndNavMeshStage()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != OutputScenePath)
            {
                scene = EditorSceneManager.OpenScene(OutputScenePath, OpenSceneMode.Single);
            }

            // Tambahkan teras depan di luar Door_1F_Hall_Locked (Z = 10) agar pintu tidak mengarah ke ruang kosong
            EnsureExitPorch();

            // Pastikan Interactables & AI_Ghosts tidak memotong NavMesh saat bake
            var interactables = FindRoot(scene, "Interactables");
            if (interactables != null)
            {
                var mod = interactables.GetComponent<NavMeshModifier>() ?? interactables.AddComponent<NavMeshModifier>();
                mod.ignoreFromBuild = true;
            }

            DestroyRootIfExists(scene, "AI_Ghosts");
            DestroyRootIfExists(scene, "NavMesh");

            var player = FindRoot(scene, "Player");
            var playerTransform = player != null ? player.transform : null;
            var caughtEvent = AssetDatabase.LoadAssetAtPath<GameEventSO>(PlayerCaughtEventPath);

            var ghostsRoot = new GameObject("AI_Ghosts");
            var ghostMod = ghostsRoot.AddComponent<NavMeshModifier>();
            ghostMod.ignoreFromBuild = true;

            // 1. Kunti — patroli di 1st Floor (Living Room -> Dining Room -> Kitchen -> Hall)
            CreateGhostAgent(
                ghostsRoot.transform,
                "Ghost_Kunti",
                KuntiPrefabPath,
                targetHeight: 1.70f,
                startPos: new Vector3(8f, FirstY, 7.5f),
                waypointPositions: new[]
                {
                    new Vector3(8f, FirstY, 7.5f),
                    new Vector3(8f, FirstY, 2f),
                    new Vector3(2f, FirstY, 2f),
                    new Vector3(2f, FirstY, 6.5f)
                },
                playerTransform: playerTransform,
                caughtEvent: caughtEvent,
                patrolSpeed: 1.6f,
                chaseSpeed: 3.4f);

            // 2. Child Ghost (GhostDaughter) — patroli di 2nd Floor (Hall -> Bathroom -> Master -> Kid)
            CreateGhostAgent(
                ghostsRoot.transform,
                "Ghost_Child",
                ChildGhostPrefabPath,
                targetHeight: 1.30f,
                startPos: new Vector3(2f, SecondY, 7.5f),
                waypointPositions: new[]
                {
                    new Vector3(2f, SecondY, 8.5f),
                    new Vector3(-3f, SecondY, 8.5f),
                    new Vector3(2f, SecondY, 5.0f),
                    new Vector3(2f, SecondY, 1.5f)
                },
                playerTransform: playerTransform,
                caughtEvent: caughtEvent,
                patrolSpeed: 1.9f,
                chaseSpeed: 3.8f);

            // 3. Highlight Ghost (Cursed Priest dari Tugas 3) — patroli di Basement (Prison Corridor -> Cooking Room -> Altar)
            CreateGhostAgent(
                ghostsRoot.transform,
                "Ghost_Highlight",
                HighlightGhostPrefabPath,
                targetHeight: 2.10f,
                startPos: new Vector3(-10f, BasementY, -6f),
                waypointPositions: new[]
                {
                    new Vector3(-10f, BasementY, -1f),
                    new Vector3(-10f, BasementY, -15f),
                    new Vector3(-4f, BasementY, -15f),
                    new Vector3(-4f, BasementY, -28f),
                    new Vector3(-19f, BasementY, -28f)
                },
                playerTransform: playerTransform,
                caughtEvent: caughtEvent,
                patrolSpeed: 1.5f,
                chaseSpeed: 3.2f);

            // Bake NavMesh lintas 3 lantai + tangga ProBuilder
            var navGo = new GameObject("NavMesh");
            var surface = navGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();

            SceneManager.SetActiveScene(scene);
            EditorSceneManager.SaveScene(scene, OutputScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[LevelBlockoutBuilder] Tahap 4 (Kunti, Child Ghost, Highlight Ghost + NavMesh) selesai di: " + OutputScenePath);
        }

        private static void EnsureExitPorch()
        {
            var level = GameObject.Find("Level_Blockout");
            if (level == null) return;
            var firstFloor = level.transform.Find("1st_Floor");
            if (firstFloor == null) return;
            if (firstFloor.Find("Exit_Porch") != null) return;

            var mats = EnsureBlockoutMaterials();
            var porch = new GameObject("Exit_Porch").transform;
            porch.SetParent(firstFloor, false);
            var dummyLog = new List<(string, Bounds)>();

            // Teras depan di luar Door_1F_Hall_Locked (X: 0..4, Z: 10..13.5) + pagar pembatas 1.1m
            AddBox(porch, "Floor_1F_ExitPorch", 0f - H, 4f + H, FirstY - Slab, FirstY, 10f + H, 13.5f + H, mats.Floor, dummyLog);
            AddBox(porch, "Rail_ExitPorch_North", 0f - H, 4f + H, FirstY, FirstY + 1.1f, 13.5f - H, 13.5f + H, mats.Wall, dummyLog);
            AddBox(porch, "Rail_ExitPorch_West", 0f - H, 0f + H, FirstY, FirstY + 1.1f, 10f + H, 13.5f - H, mats.Wall, dummyLog);
            AddBox(porch, "Rail_ExitPorch_East", 4f - H, 4f + H, FirstY, FirstY + 1.1f, 10f + H, 13.5f - H, mats.Wall, dummyLog);
        }

        private static void CreateGhostAgent(
            Transform parent,
            string ghostName,
            string prefabPath,
            float targetHeight,
            Vector3 startPos,
            Vector3[] waypointPositions,
            Transform playerTransform,
            GameEventSO caughtEvent,
            float patrolSpeed,
            float chaseSpeed)
        {
            var group = new GameObject(ghostName + "_Group").transform;
            group.SetParent(parent, false);

            var wpRoot = new GameObject("Waypoints").transform;
            wpRoot.SetParent(group, false);
            var waypoints = new Transform[waypointPositions.Length];
            for (int i = 0; i < waypointPositions.Length; i++)
            {
                var wp = new GameObject($"WP_{i + 1}").transform;
                wp.SetParent(wpRoot, false);
                wp.position = waypointPositions[i];
                waypoints[i] = wp;
            }

            // Root AI terpisah dari child Model agar tinggi & posisi kaki setiap prefab 3D
            // (termasuk GLB yang pivot-nya di tengah) selalu menapak tepat di Y = 0.
            var ghost = new GameObject(ghostName);
            ghost.transform.SetParent(group, false);
            ghost.transform.position = startPos;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                model.name = "Model";
                model.transform.SetParent(ghost.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                var renderers = model.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    var bounds = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

                    if (bounds.size.y > 0.05f)
                    {
                        float factor = targetHeight / bounds.size.y;
                        model.transform.localScale *= factor;

                        // Hitung ulang posisi kaki setelah skala diubah agar menapak tepat di lantai
                        bounds = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                        float footDelta = startPos.y - bounds.min.y;
                        model.transform.position += new Vector3(0f, footDelta, 0f);
                    }
                }
                MuteAudioSources(model);
            }

            var agent = ghost.AddComponent<NavMeshAgent>();
            agent.speed = patrolSpeed;
            agent.radius = 0.35f;
            agent.height = Mathf.Clamp(targetHeight, 1.2f, 2.2f);

            var col = ghost.AddComponent<CapsuleCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, targetHeight * 0.5f, 0f);
            col.radius = 0.45f;
            col.height = targetHeight;

            var rb = ghost.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var sight = ghost.AddComponent<GhostSight>();
            if (playerTransform != null) SetObjectField(sight, "_target", playerTransform);
            SetFloatField(sight, "_eyeHeight", targetHeight * 0.85f);

            var ai = ghost.AddComponent<GhostAI>();
            SetFloatField(ai, "_patrolSpeed", patrolSpeed);
            SetFloatField(ai, "_chaseSpeed", chaseSpeed);
            SetTransformArrayField(ai, "_waypoints", waypoints);

            var catchComp = ghost.AddComponent<GhostCatch>();
            if (caughtEvent != null) SetObjectField(catchComp, "_playerCaughtEvent", caughtEvent);
        }

        private static void SetFloatField(Object target, string fieldName, float value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.floatValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetTransformArrayField(Object target, string fieldName, Transform[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop != null && prop.isArray)
            {
                prop.arraySize = values.Length;
                for (int i = 0; i < values.Length; i++)
                {
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void RemoveExtraPointLights()
        {
            var lightingWrapper = GameObject.Find("Lighting");
            if (lightingWrapper != null)
            {
                var dir = lightingWrapper.transform.Find("Directional Light");
                if (dir != null)
                {
                    dir.SetParent(null);
                    var l = dir.GetComponent<Light>();
                    if (l != null) l.intensity = 1.0f;
                }
                Object.DestroyImmediate(lightingWrapper);
            }

            // Hapus Point Light sisa di luar Player (FlashlightSpot pada kamera Player tetap dipertahankan)
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (var light in lights)
            {
                if (light == null) continue;
                if (light.type == LightType.Point && light.gameObject.name.StartsWith("Light_"))
                {
                    Object.DestroyImmediate(light.gameObject);
                }
            }

            EnsureDirectionalLight();
        }

        private static void BuildInteractables(
            GameObject doorRotTemplate,
            GameObject doorSlideTemplate,
            GameObject doorLockedTemplate,
            GameObject closetTemplate)
        {
            var root = new GameObject("Interactables").transform;
            var doorsRoot = new GameObject("Doors").transform;
            doorsRoot.SetParent(root, false);
            var keysRoot = new GameObject("Keys").transform;
            keysRoot.SetParent(root, false);
            var batteriesRoot = new GameObject("Batteries").transform;
            batteriesRoot.SetParent(root, false);
            var closetsRoot = new GameObject("Closets").transform;
            closetsRoot.SetParent(root, false);

            var staticDoorMat = GetOrCreateMat("Mat_Door_Static", new Color(0.85f, 0.22f, 0.22f), null);

            // --- Pintu 1st Floor (sesuai bukaan 1.6m x 2.5m) ---
            SpawnRotatingDoor(doorsRoot, doorLockedTemplate, "Door_1F_Hall_Locked", new Vector3(2f, FirstY, 10f), 0f, true, "key_hall_1f");
            SpawnRotatingDoor(doorsRoot, doorRotTemplate, "Door_1F_Hall_Living", new Vector3(4f, FirstY, 6.5f), 90f, false, "");
            SpawnRotatingDoor(doorsRoot, doorRotTemplate, "Door_1F_Living_Dining", new Vector3(8f, FirstY, 4f), 0f, false, "");
            SpawnSlidingDoor(doorsRoot, doorSlideTemplate, "Door_1F_Hall_Kitchen", new Vector3(2f, FirstY, 4f), isOnXWall: true);
            CreateStaticDoor(doorsRoot, "Door_1F_Dining_Static", new Vector3(8f, FirstY + DoorH * 0.5f, 0f), new Vector3(DoorW, DoorH, 0.16f), staticDoorMat);

            // --- Pintu 2nd Floor ---
            SpawnRotatingDoor(doorsRoot, doorRotTemplate, "Door_2F_Bathroom", new Vector3(0f, SecondY, 8.5f), 90f, false, "");
            SpawnRotatingDoor(doorsRoot, doorLockedTemplate, "Door_2F_MasterBedroom_Locked", new Vector3(4f, SecondY, 7.5f), 90f, true, "key_master_bedroom");
            SpawnRotatingDoor(doorsRoot, doorLockedTemplate, "Door_2F_KidBedroom_Locked", new Vector3(4f, SecondY, 2.5f), 90f, true, "key_kid_bedroom");

            // --- Pintu Basement ---
            SpawnRotatingDoor(doorsRoot, doorLockedTemplate, "Door_Basement_Storage_Locked", new Vector3(-6f, BasementY, 4.0f), 90f, true, "key_storage");
            SpawnSlidingDoor(doorsRoot, doorSlideTemplate, "Door_Basement_Prison1", new Vector3(-8f, BasementY, -4f), isOnXWall: false);
            SpawnSlidingDoor(doorsRoot, doorSlideTemplate, "Door_Basement_Prison2", new Vector3(-12f, BasementY, -4f), isOnXWall: false);
            SpawnSlidingDoor(doorsRoot, doorSlideTemplate, "Door_Basement_Prison3", new Vector3(-12f, BasementY, -8f), isOnXWall: false);
            SpawnSlidingDoor(doorsRoot, doorSlideTemplate, "Door_Basement_Prison4", new Vector3(-8f, BasementY, -8f), isOnXWall: false);

            // --- Keys (PickupItem) diletakkan di atas meja ProBuilder agar mudah dilihat & di-interact ---
            var keyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KeyPrefabPath);
            var mats = EnsureBlockoutMaterials();
            var tablesRoot = PrepareTablesRoot();

            SpawnKeyOnTable(keysRoot, tablesRoot, keyPrefab, "Key_Hall_1F", "key_hall_1f", "Kunci Hall 1F", new Vector3(10.5f, FirstY, 2.0f), mats.Stair);
            SpawnKeyOnTable(keysRoot, tablesRoot, keyPrefab, "Key_MasterBedroom", "key_master_bedroom", "Kunci Master Bedroom", new Vector3(-4.8f, SecondY, 8.5f), mats.Stair);
            SpawnKeyOnTable(keysRoot, tablesRoot, keyPrefab, "Key_KidBedroom", "key_kid_bedroom", "Kunci Kid Bedroom", new Vector3(10.8f, SecondY, 9.2f), mats.Stair);
            SpawnKeyOnTable(keysRoot, tablesRoot, keyPrefab, "Key_Storage", "key_storage", "Kunci Storage Basement", new Vector3(-12.8f, BasementY, 8.5f), mats.Stair);

            // --- Batteries (PickupItem sesuai 6 titik heksagon biru floorplan) di atas meja ProBuilder ---
            var batteryPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatteryPrefabPath);
            SpawnBatteryOnTable(batteriesRoot, tablesRoot, batteryPrefab, "Battery_1F_Kitchen", new Vector3(1.0f, FirstY, 1.0f), mats.Stair);
            SpawnBatteryOnTable(batteriesRoot, tablesRoot, batteryPrefab, "Battery_2F_Bathroom", new Vector3(-3.0f, SecondY, 9.3f), mats.Stair);
            SpawnBatteryOnTable(batteriesRoot, tablesRoot, batteryPrefab, "Battery_2F_Hall", new Vector3(2.0f, SecondY, 0.7f), mats.Stair);
            SpawnBatteryOnTable(batteriesRoot, tablesRoot, batteryPrefab, "Battery_2F_MasterBedroom", new Vector3(8.0f, SecondY, 9.3f), mats.Stair);
            SpawnBatteryOnTable(batteriesRoot, tablesRoot, batteryPrefab, "Battery_B_Storage", new Vector3(-12.8f, BasementY, 6.0f), mats.Stair);
            SpawnBatteryOnTable(batteriesRoot, tablesRoot, batteryPrefab, "Battery_B_Prison4", new Vector3(-5.0f, BasementY, -8.8f), mats.Stair);

            // --- Closets (tempat sembunyi di tiap lantai) ---
            if (closetTemplate != null)
            {
                SpawnCloset(closetsRoot, closetTemplate, "Closet_1F_LivingRoom", new Vector3(11.2f, FirstY, 8.5f), -90f);
                SpawnCloset(closetsRoot, closetTemplate, "Closet_2F_MasterBedroom", new Vector3(11.2f, SecondY, 6.5f), -90f);
                SpawnCloset(closetsRoot, closetTemplate, "Closet_B_Storage", new Vector3(-13.2f, BasementY, 3.0f), 90f);
            }
        }

        private static void SpawnRotatingDoor(Transform parent, GameObject template, string name, Vector3 pos, float rotY, bool isLocked, string keyId)
        {
            if (template == null) return;
            var go = Object.Instantiate(template);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            // Sesuaikan skala prefab pintu (1.12 x 2.16) agar pas ke bukaan blockout (1.6 x 2.5)
            go.transform.localScale = new Vector3(1.43f, 1.16f, 1.0f);

            var door = go.GetComponent<Door>();
            if (door != null)
            {
                SetBoolField(door, "_isLocked", isLocked);
                SetStringField(door, "_requiredKeyId", keyId);
                SetObjectField(door, "_openClip", null);
                SetObjectField(door, "_closeClip", null);
                SetObjectField(door, "_lockedClip", null);
            }
            MuteAudioSources(go);
        }

        private static void SpawnSlidingDoor(Transform parent, GameObject template, string name, Vector3 centerPos, bool isOnXWall)
        {
            if (template == null) return;
            var go = Object.Instantiate(template);
            go.name = name;
            go.transform.SetParent(parent, false);

            // Pivot Door_Sliding berada di tepi (offset lokal +0.54 pada sumbu lebar Z),
            // jadi digeser setengah lebar agar tepat berada di tengah bukaan pintu.
            const float widthScale = 1.42f;
            float halfOffset = 0.54f * widthScale;
            var pos = centerPos;
            float rotY;
            if (isOnXWall)
            {
                rotY = 90f;
                pos.x -= halfOffset;
            }
            else
            {
                rotY = 0f;
                pos.z -= halfOffset;
            }

            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));
            go.transform.localScale = new Vector3(1.0f, 1.16f, widthScale);

            var door = go.GetComponent<Door>();
            if (door != null)
            {
                SetBoolField(door, "_isLocked", false);
                SetStringField(door, "_requiredKeyId", "");
                SetObjectField(door, "_openClip", null);
                SetObjectField(door, "_closeClip", null);
                SetObjectField(door, "_lockedClip", null);
            }
            MuteAudioSources(go);
        }

        private static void CreateStaticDoor(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
        {
            var pb = ShapeGenerator.GenerateCube(PivotLocation.Center, size);
            pb.gameObject.name = name;
            pb.transform.SetParent(parent, false);
            pb.transform.position = center;
            pb.ToMesh();
            pb.Refresh();

            var renderer = pb.GetComponent<MeshRenderer>();
            if (renderer != null && mat != null) renderer.sharedMaterial = mat;
            if (pb.GetComponent<Collider>() == null) pb.gameObject.AddComponent<MeshCollider>();
            pb.gameObject.isStatic = true;
        }

        private const float TableHeight = 0.85f;

        private static Transform PrepareTablesRoot()
        {
            var level = GameObject.Find("Level_Blockout");
            Transform parent = level != null ? level.transform : null;
            if (parent != null)
            {
                var existing = parent.Find("Tables");
                if (existing != null) Object.DestroyImmediate(existing.gameObject);
            }
            var tables = new GameObject("Tables").transform;
            if (parent != null) tables.SetParent(parent, false);
            return tables;
        }

        private static void CreateProBuilderTable(Transform tablesRoot, string name, Vector3 floorPos, Material mat)
        {
            var table = new GameObject(name).transform;
            table.SetParent(tablesRoot, false);
            table.position = floorPos;

            var dummy = new List<(string, Bounds)>();
            const float w = 0.80f;
            const float d = 0.55f;
            const float topT = 0.08f;
            const float leg = 0.06f;
            float legH = TableHeight - topT;

            // Daun meja + 4 kaki memakai ProBuilderMesh dengan collider agar player & NavMesh tidak menembus meja
            AddBox(table, "Top", floorPos.x - w * 0.5f, floorPos.x + w * 0.5f, floorPos.y + legH, floorPos.y + TableHeight, floorPos.z - d * 0.5f, floorPos.z + d * 0.5f, mat, dummy);
            float lx = w * 0.5f - leg * 0.5f - 0.03f;
            float lz = d * 0.5f - leg * 0.5f - 0.03f;
            AddBox(table, "Leg_FL", floorPos.x - lx - leg * 0.5f, floorPos.x - lx + leg * 0.5f, floorPos.y, floorPos.y + legH, floorPos.z - lz - leg * 0.5f, floorPos.z - lz + leg * 0.5f, mat, dummy);
            AddBox(table, "Leg_FR", floorPos.x + lx - leg * 0.5f, floorPos.x + lx + leg * 0.5f, floorPos.y, floorPos.y + legH, floorPos.z - lz - leg * 0.5f, floorPos.z - lz + leg * 0.5f, mat, dummy);
            AddBox(table, "Leg_BL", floorPos.x - lx - leg * 0.5f, floorPos.x - lx + leg * 0.5f, floorPos.y, floorPos.y + legH, floorPos.z + lz - leg * 0.5f, floorPos.z + lz + leg * 0.5f, mat, dummy);
            AddBox(table, "Leg_BR", floorPos.x + lx - leg * 0.5f, floorPos.x + lx + leg * 0.5f, floorPos.y, floorPos.y + legH, floorPos.z + lz - leg * 0.5f, floorPos.z + lz + leg * 0.5f, mat, dummy);
        }

        private static void SpawnKeyOnTable(Transform keysRoot, Transform tablesRoot, GameObject prefab, string name, string itemId, string displayName, Vector3 floorPos, Material tableMat)
        {
            CreateProBuilderTable(tablesRoot, "Table_" + name, floorPos, tableMat);
            // Offset +0.01 di atas daun meja agar kunci menapak pas (offMin kunci = -0.003m)
            var itemPos = new Vector3(floorPos.x, floorPos.y + TableHeight + 0.01f, floorPos.z);
            SpawnKey(keysRoot, prefab, name, itemId, displayName, itemPos);
        }

        private static void SpawnBatteryOnTable(Transform batteriesRoot, Transform tablesRoot, GameObject prefab, string name, Vector3 floorPos, Material tableMat)
        {
            CreateProBuilderTable(tablesRoot, "Table_" + name, floorPos, tableMat);
            // Offset +0.03 di atas daun meja agar baterai menapak pas (offMin baterai = -0.027m)
            var itemPos = new Vector3(floorPos.x, floorPos.y + TableHeight + 0.03f, floorPos.z);
            SpawnBattery(batteriesRoot, prefab, name, itemPos);
        }

        private static void SpawnKey(Transform parent, GameObject prefab, string name, string itemId, string displayName, Vector3 pos)
        {
            GameObject go = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab)
                : GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var pickup = go.GetComponent<PickupItem>() ?? go.AddComponent<PickupItem>();
            SetStringField(pickup, "_itemId", itemId);
            SetStringField(pickup, "_displayName", displayName);
        }

        private static void SpawnBattery(Transform parent, GameObject prefab, string name, Vector3 pos)
        {
            GameObject go = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab)
                : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            if (go.GetComponent<Collider>() == null)
            {
                var box = go.AddComponent<BoxCollider>();
                box.size = Vector3.one * 0.4f;
            }
            var pickup = go.GetComponent<PickupItem>() ?? go.AddComponent<PickupItem>();
            SetStringField(pickup, "_itemId", "battery");
            SetStringField(pickup, "_displayName", "Battery");
        }

        private static void SpawnCloset(Transform parent, GameObject template, string name, Vector3 pos, float rotY)
        {
            var go = Object.Instantiate(template);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, rotY, 0f));

            var closet = go.GetComponent<Closet>();
            if (closet != null) SetObjectField(closet, "_clip", null);
            MuteAudioSources(go);
        }

        private static void MuteAudioSources(GameObject go)
        {
            foreach (var src in go.GetComponentsInChildren<AudioSource>(true))
            {
                src.clip = null;
                src.playOnAwake = false;
            }
        }

        private static void DestroyRootIfExists(Scene scene, string rootName)
        {
            var existing = FindRoot(scene, rootName);
            if (existing != null) Object.DestroyImmediate(existing);
        }

        private static GameObject FindRoot(Scene scene, string rootName)
        {
            foreach (var go in scene.GetRootGameObjects())
            {
                if (go.name == rootName) return go;
            }
            return null;
        }

        private static GameObject CloneFromScene(Scene sourceScene, string rootName, Scene targetScene)
        {
            var src = FindRoot(sourceScene, rootName);
            if (src == null) return null;

            var clone = Object.Instantiate(src);
            clone.name = rootName;
            SceneManager.MoveGameObjectToScene(clone, targetScene);
            return clone;
        }

        private static void AddIfPresent<T>(GameObject go, List<Behaviour> list) where T : Behaviour
        {
            var comp = go.GetComponent<T>();
            if (comp != null) list.Add(comp);
        }

        private static void SetObjectField(Object target, string fieldName, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetBoolField(Object target, string fieldName, bool value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.boolValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetStringField(Object target, string fieldName, string value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.stringValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetObjectArrayField(Object target, string fieldName, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(fieldName);
            if (prop != null && prop.isArray)
            {
                prop.arraySize = values.Length;
                for (int i = 0; i < values.Length; i++)
                {
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void BuildFirstFloor(Transform parent, BlockoutMaterials mats, List<(string, Bounds)> log)
        {
            var root = new GameObject("1st_Floor").transform;
            root.SetParent(parent, false);
            var ceilings = new GameObject("Ceilings").transform;
            ceilings.SetParent(root, false);

            float y0 = FirstY;
            float y1 = FirstY + ClearH; // 3.6

            // --- Lantai 1st Floor (Y: -0.4..0.0) ---
            // Main: Hall (0..4, 4..10), Living (4..12, 4..10), Kitchen (0..4, 0..4), Dining (4..12, 0..4)
            AddBox(root, "Floor_1F_Main", 0f - H, 12f + H, y0 - Slab, y0, 0f - H, 10f + H, mats.Floor, log);
            // Lorong akses tangga ke 2nd Floor (X: -8..0, Z: 4.4..7.0) + landing bawah tangga (X: -8..-6, Z: 2.0..4.4)
            // Z max berhenti di 7.0 - H agar pas dengan Wall_StairB_SouthShaft tanpa overlap
            AddBox(root, "Floor_1F_StairPassage", -8f - H, 0f - H, y0 - Slab, y0, 4.4f - H, 7.0f - H, mats.Floor, log);
            AddBox(root, "Floor_1F_StairLanding2F", -8f - H, -6f, y0 - Slab, y0, 2.0f - H, 4.4f - H, mats.Floor, log);

            // Plafon khusus lorong tangga 1F -> 2F (Y: 3.6..4.0)
            AddBox(ceilings, "Ceiling_1F_StairPassage", -8f - H, 0f - H, y1, y1 + Slab, 4.4f + H, 7.0f - H, mats.Ceiling, log);

            // --- Dinding Luar 1st Floor (X-wall menutup sudut penuh [-H..+H], Z-wall pas di antara X-wall) ---
            // Utara (Z = 10): Hall punya Locked Door di X = 2
            AddWallXWithDoor(root, "Wall_1F_North_Hall", 0f - H, 4f, 10f, y0, y1, 2f, mats.Wall, log);
            AddWallX(root, "Wall_1F_North_Living", 4f, 12f + H, 10f, y0, y1, mats.Wall, log);
            // Selatan (Z = 0): Dining punya Static Door di X = 8
            AddWallX(root, "Wall_1F_South_Kitchen", 0f - H, 4f, 0f, y0, y1, mats.Wall, log);
            AddWallXWithDoor(root, "Wall_1F_South_Dining", 4f, 12f + H, 0f, y0, y1, 8f, mats.Wall, log);
            // Timur (X = 12)
            AddWallZ(root, "Wall_1F_East", 12f, 0f + H, 10f - H, y0, y1, mats.Wall, log);
            // Barat (X = 0): Kitchen tertutup sampai sudut Z = 4.4 + H, terbuka ke StairPassage (4.4..7.0) dan Basement Stair (7.0..10.0)
            AddWallZ(root, "Wall_1F_West_Kitchen", 0f, 0f + H, 4.4f + H, y0, y1, mats.Wall, log);

            // --- Sekat Dalam 1st Floor (Kitchen <-> Dining terbuka sesuai floorplan) ---
            AddWallZWithDoor(root, "Wall_1F_Hall_Living", 4f, 4f + H, 10f - H, y0, y1, 6.5f, mats.Wall, log);
            AddWallXWithDoor(root, "Wall_1F_Hall_Kitchen", 0f + H, 4f + H, 4f, y0, y1, 2f, mats.Wall, log);
            AddWallXWithDoor(root, "Wall_1F_Living_Dining", 4f + H, 12f - H, 4f, y0, y1, 8f, mats.Wall, log);

            // --- Dinding Lorong Tangga 1F -> 2F (menerus sampai ke 2F tanpa celah horizontal!) ---
            // Dinding Barat shaft (X = -8): dari lantai 1F (0.0) penuh ke plafon 2F (7.6) di Z: 2.0..4.4, dan 0..3.6 di Z: 4.4..7.0
            AddWallZ(root, "Wall_Stair2F_WestShaft", -8f, 2.0f + H, 4.4f + H, y0, SecondY + ClearH, mats.Wall, log);
            AddWallZ(root, "Wall_1F_PassageWest", -8f, 4.4f + H, 7.0f - H, y0, y1, mats.Wall, log);
            // Dinding Selatan shaft (Z = 2.0): menerus dari 0.0 sampai 7.6 (menutup 1F & 2F stairwell tanpa celah)
            AddWallX(root, "Wall_Stair2F_SouthShaft", -8f - H, 0f - H, 2.0f, y0, SecondY + ClearH, mats.Wall, log);
            // Dinding pemisah di Z = 4.4: X: -6..0 menerus 0.0..7.6; X: -8..-6 terbuka di bawah (0..3.6) dan tertutup di atas (3.6..7.6)
            AddWallX(root, "Wall_Stair2F_NorthShaft", -6f, 0f - H, 4.4f, y0, SecondY + ClearH, mats.Wall, log);
            AddWallX(root, "Wall_Stair2F_NorthUpper", -8f + H, -6f, 4.4f, y1, SecondY + ClearH, mats.Wall, log);
            // Dinding Utara lorong (Z = 7.0): mulai dari y0 - Slab agar menutup penuh tanpa celah bawah
            AddWallX(root, "Wall_1F_PassageNorth", -8f - H, -6f - H, 7.0f, y0 - Slab, y1, mats.Wall, log);

            // --- Dinding Shaft Tangga Basement (X: -6..0, Z: 7.0..10.0) menerus dari Basement (-4.0) ke bawah lantai Bathroom (3.6) ---
            AddWallX(root, "Wall_StairB_NorthShaft", -6f - H, 0f - H, 10.0f, BasementY, y1, mats.Wall, log);
            AddWallX(root, "Wall_StairB_SouthShaft", -6f - H, 0f - H, 7.0f, BasementY, y1, mats.Wall, log);
            // Penutup atas di ujung barat shaft (X = -6, Z: 7.0..10.0): terbuka di bawah (-4..0) untuk masuk Storage Room, tertutup di atas (0..3.6)
            AddWallZ(root, "Wall_StairB_WestUpper", -6f, 7.0f + H, 10.0f - H, y0, y1, mats.Wall, log);
            // Dinding penopang bawah tangga Basement di sisi Timur (X = 0, Z: 7.0..10.0, Y: -4.0..-0.4)
            AddWallZ(root, "Wall_StairB_EastLower", 0f, 7.0f + H, 10.0f - H, BasementY, y0 - Slab, mats.Wall, log);
        }

        private static void BuildSecondFloor(Transform parent, BlockoutMaterials mats, List<(string, Bounds)> log)
        {
            var root = new GameObject("2nd_Floor").transform;
            root.SetParent(parent, false);
            var ceilings = new GameObject("Ceilings").transform;
            ceilings.SetParent(root, false);

            float y0 = SecondY;
            float y1 = SecondY + ClearH; // 7.6

            // --- Lantai 2nd Floor (Y: 3.6..4.0) sekaligus menjadi plafon 1st Floor ---
            // Main (X: 0..12, Z: 0..10) sejajar penuh dengan 1st Floor
            AddBox(root, "Floor_2F_Main", 0f - H, 12f + H, y0 - Slab, y0, 0f - H, 10f + H, mats.Floor, log);
            // Bathroom (X: -6..0, Z: 7.0..10.0) sejajar penuh di atas shaft tangga Basement
            AddBox(root, "Floor_2F_Bathroom", -6f - H, 0f - H, y0 - Slab, y0, 7.0f - H, 10.0f + H, mats.Floor, log);

            // --- Plafon / Atap 2nd Floor (Y: 7.6..8.0) ---
            AddBox(ceilings, "Ceiling_2F_Main", 0f - H, 12f + H, y1, y1 + Slab, 0f - H, 10f + H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_2F_Bathroom", -6f - H, 0f - H, y1, y1 + Slab, 7.0f - H, 10.0f + H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_2F_Stairwell", -8f - H, 0f - H, y1, y1 + Slab, 2.0f - H, 4.4f + H, mats.Ceiling, log);

            // --- Dinding Luar 2nd Floor ---
            AddWallX(root, "Wall_2F_North", -6f - H, 12f + H, 10.0f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_2F_East", 12f, 0f + H, 10f - H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_2F_South", 0f - H, 12f + H, 0.0f, y0, y1, mats.Wall, log);

            // Sisi Barat Bathroom & Hall (bukaan tangga ke 1F di X = 0, Z: 2.0..4.4)
            AddWallZ(root, "Wall_2F_Bath_West", -6f, 7.0f + H, 10.0f - H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_2F_Bath_South", -6f - H, 0f - H, 7.0f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_2F_Hall_West_South", 0f, 0f + H, 2.0f + H, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_2F_Hall_West_Mid", 0f, 4.4f - H, 7.0f + H, y0, y1, mats.Wall, log);

            // --- Sekat Dalam 2nd Floor ---
            // Hall <-> Bathroom (X = 0, Z: 7.0..10.0) pintu di Z = 8.5
            AddWallZWithDoor(root, "Wall_2F_Hall_Bath", 0f, 7.0f + H, 10.0f - H, y0, y1, 8.5f, mats.Wall, log);
            // Hall <-> Master Bedroom (X = 4, Z: 5.0..10.0) Locked Door di Z = 7.5
            AddWallZWithDoor(root, "Wall_2F_Hall_Master", 4f, 5.0f + H, 10.0f - H, y0, y1, 7.5f, mats.Wall, log);
            // Hall <-> Kid Bedroom (X = 4, Z: 0.0..5.0) Locked Door di Z = 2.5
            AddWallZWithDoor(root, "Wall_2F_Hall_Kid", 4f, 0.0f + H, 5.0f - H, y0, y1, 2.5f, mats.Wall, log);
            // Master Bedroom <-> Kid Bedroom (Z = 5.0, X: 4..12)
            AddWallX(root, "Wall_2F_Master_Kid", 4f - H, 12f - H, 5.0f, y0, y1, mats.Wall, log);
        }

        private static void BuildBasement(Transform parent, BlockoutMaterials mats, List<(string, Bounds)> log)
        {
            var root = new GameObject("Basement").transform;
            root.SetParent(parent, false);
            var ceilings = new GameObject("Ceilings").transform;
            ceilings.SetParent(root, false);

            float y0 = BasementY;          // -4.0
            float y1 = BasementY + ClearH; // -0.4 (tepat di bawah plat lantai 1F -0.4..0.0!)

            // --- Lantai Basement (Y: -4.4..-4.0), semua partisi non-overlapping ---
            AddBox(root, "Floor_B_Storage", -14f - H, -6f, y0 - Slab, y0, 1f - H, 10f + H, mats.Floor, log);
            AddBox(root, "Floor_B_StairWellBase", -6f, 0f + H, y0 - Slab, y0, 7.0f - H, 10f + H, mats.Floor, log);
            AddBox(root, "Floor_B_EastSideCorridor", -6f, -3f + H, y0 - Slab, y0, -2f - H, 7.0f - H, mats.Floor, log);
            AddBox(root, "Floor_B_Connector", -12f - H, -6f, y0 - Slab, y0, -2f - H, 1f - H, mats.Floor, log);

            AddBox(root, "Floor_B_PrisonCorridor", -12f - H, -8f + H, y0 - Slab, y0, -17f - H, -2f - H, mats.Floor, log);
            AddBox(root, "Floor_B_PrisonCell23", -16f - H, -12f - H, y0 - Slab, y0, -10f - H, -2f + H, mats.Floor, log);
            AddBox(root, "Floor_B_PrisonCell14", -8f + H, -4f + H, y0 - Slab, y0, -10f - H, -2f - H, mats.Floor, log);

            AddBox(root, "Floor_B_JogEast", -8f + H, -2f + H, y0 - Slab, y0, -17f - H, -13f + H, mats.Floor, log);
            AddBox(root, "Floor_B_SouthCorridor", -6f - H, -2f + H, y0 - Slab, y0, -25f - H, -17f - H, mats.Floor, log);
            AddBox(root, "Floor_B_CookingRoom", -8f - H, 0f + H, y0 - Slab, y0, -31f - H, -25f - H, mats.Floor, log);
            AddBox(root, "Floor_B_AltarCorridor", -16f - H, -8f - H, y0 - Slab, y0, -29.5f - H, -26.5f + H, mats.Floor, log);
            AddBox(root, "Floor_B_Altar", -22f - H, -16f - H, y0 - Slab, y0, -31f - H, -25f + H, mats.Floor, log);

            // --- Plafon Basement (Y: -0.4..0.0), tidak overlap dengan plat 1F (Floor_1F_StairPassage & Floor_1F_StairLanding2F) ---
            // Area X: -8..0, Z: 4.4..7.0 sudah tertutup Floor_1F_StairPassage; X: -8..-6, Z: 2.0..4.4 sudah tertutup Floor_1F_StairLanding2F
            AddBox(ceilings, "Ceiling_B_StorageWest", -14f - H, -8f - H, y1, y1 + Slab, 1f - H, 10f + H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_StorageNorthMid", -8f - H, -6f - H, y1, y1 + Slab, 7.0f + H, 10f + H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_StorageSouthMid", -8f - H, -6f, y1, y1 + Slab, 1f - H, 2.0f - H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_EastSideSouth", -6f, -3f + H, y1, y1 + Slab, -2f - H, 4.4f - H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_Connector", -12f - H, -6f, y1, y1 + Slab, -2f - H, 1f - H, mats.Ceiling, log);

            AddBox(ceilings, "Ceiling_B_PrisonCorridor", -12f - H, -8f + H, y1, y1 + Slab, -17f - H, -2f - H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_PrisonCell23", -16f - H, -12f - H, y1, y1 + Slab, -10f - H, -2f + H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_PrisonCell14", -8f + H, -4f + H, y1, y1 + Slab, -10f - H, -2f - H, mats.Ceiling, log);

            AddBox(ceilings, "Ceiling_B_JogEast", -8f + H, -2f + H, y1, y1 + Slab, -17f - H, -13f + H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_SouthCorridor", -6f - H, -2f + H, y1, y1 + Slab, -25f - H, -17f - H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_CookingRoom", -8f - H, 0f + H, y1, y1 + Slab, -31f - H, -25f - H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_AltarCorridor", -16f - H, -8f - H, y1, y1 + Slab, -29.5f - H, -26.5f + H, mats.Ceiling, log);
            AddBox(ceilings, "Ceiling_B_Altar", -22f - H, -16f - H, y1, y1 + Slab, -31f - H, -25f + H, mats.Ceiling, log);

            // --- Dinding Storage Room & East Side Corridor ---
            AddWallX(root, "Wall_B_Storage_North", -14f - H, -6f - H, 10f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Storage_West", -14f, 1f + H, 10f - H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Storage_South", -14f - H, -6f + H, 1f, y0, y1, mats.Wall, log);
            // Sisi Timur Storage Room (X = -6): Locked Door di Z = 4.0, terbuka ke tangga Basement di Z: 7.0..10.0
            AddWallZWithDoor(root, "Wall_B_Storage_East", -6f, 1f + H, 7.0f - H, y0, y1, 4.0f, mats.Wall, log);

            // East Side Corridor & Connector (dinding utara memakai Wall_StairB_SouthShaft di Z = 7.0 tanpa double wall)
            AddWallZ(root, "Wall_B_SideCorr_East", -3f, -2f + H, 7.0f - H, y0, y1, mats.Wall, log);
            // Satu dinding bersama Z = -2 untuk South EastSideCorridor & North PrisonCell #1 (tanpa double wall!)
            AddWallX(root, "Wall_B_SideCorr_South", -8f - H, -3f + H, -2f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Connector_West", -12f, -2f + H, 1f - H, y0, y1, mats.Wall, log);

            // --- Dinding Prison Cells #2 & #3 (Barat) ---
            AddWallZ(root, "Wall_B_Cell23_West", -16f, -10f + H, -2f - H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Cell2_North", -16f - H, -12f + H, -2f, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Cell23_Mid", -16f + H, -12f - H, -6f, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Cell3_South", -16f - H, -12f + H, -10f, y0, y1, mats.Wall, log);
            AddWallZWithDoor(root, "Wall_B_Cell2_Door", -12f, -6f, -2f - H, y0, y1, -4f, mats.Wall, log);
            AddWallZWithDoor(root, "Wall_B_Cell3_Door", -12f, -10f + H, -6f, y0, y1, -8f, mats.Wall, log);

            // --- Dinding Prison Cells #1 & #4 (Timur) ---
            AddWallZ(root, "Wall_B_Cell14_East", -4f, -10f + H, -2f - H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Cell14_Mid", -8f + H, -4f - H, -6f, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Cell4_South", -8f - H, -4f + H, -10f, y0, y1, mats.Wall, log);
            AddWallZWithDoor(root, "Wall_B_Cell1_Door", -8f, -6f, -2f - H, y0, y1, -4f, mats.Wall, log);
            AddWallZWithDoor(root, "Wall_B_Cell4_Door", -8f, -10f + H, -6f, y0, y1, -8f, mats.Wall, log);

            // --- Dinding Prison Corridor -> Jog East -> South Corridor ---
            AddWallZ(root, "Wall_B_Corr_West", -12f, -17f + H, -10f - H, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Corr_East", -8f, -13f + H, -10f - H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Jog_North", -8f - H, -2f + H, -13f, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Jog_South", -12f - H, -6f + H, -17f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_SouthCorr_East", -2f, -25f + H, -13f - H, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_SouthCorr_West", -6f, -25f + H, -17f - H, y0, y1, mats.Wall, log);

            // --- Dinding Cooking Room ---
            AddWallX(root, "Wall_B_Cook_NorthL", -8f - H, -6f + H, -25f, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Cook_NorthR", -2f - H, 0f + H, -25f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Cook_East", 0f, -31f + H, -25f - H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Cook_South", -8f - H, 0f + H, -31f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Cook_WestN", -8f, -26.5f + H, -25f - H, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Cook_WestS", -8f, -31f + H, -29.5f - H, y0, y1, mats.Wall, log);

            // --- Dinding Altar Corridor & Altar ---
            AddWallX(root, "Wall_B_AltarCorr_North", -16f + H, -8f + H, -26.5f, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_AltarCorr_South", -16f + H, -8f + H, -29.5f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Altar_EastN", -16f, -26.5f - H, -25f - H, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Altar_EastS", -16f, -31f + H, -29.5f + H, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Altar_North", -22f - H, -16f + H, -25f, y0, y1, mats.Wall, log);
            AddWallX(root, "Wall_B_Altar_South", -22f - H, -16f + H, -31f, y0, y1, mats.Wall, log);
            AddWallZ(root, "Wall_B_Altar_West", -22f, -31f + H, -25f - H, y0, y1, mats.Wall, log);
        }

        private static void BuildStairs(Transform parent, BlockoutMaterials mats, List<(string, Bounds)> log)
        {
            var root = new GameObject("Stairs").transform;
            root.SetParent(parent, false);

            // Lebar tangga pas di dalam dinding shaft (tanpa tembus dinding samping)
            // Stair 1F -> 2F: X: -6..-0.15, Z: 2.15..4.25 (lebar 2.1m), Y: 0.0 -> 4.0
            CreateProBuilderStair(
                root,
                "Stair_1F_To_2F",
                new Vector3(-3.075f, 2.0f, 3.2f),
                new Vector3(2.1f, 4.0f, 5.85f),
                16,
                90f,
                mats.Stair,
                log);

            // Stair Basement -> 1F: X: -6..-0.15, Z: 7.15..9.85 (lebar 2.7m), Y: -4.0 -> 0.0
            CreateProBuilderStair(
                root,
                "Stair_1F_To_Basement",
                new Vector3(-3.075f, -2.0f, 8.5f),
                new Vector3(2.7f, 4.0f, 5.85f),
                16,
                90f,
                mats.Stair,
                log);
        }

        private static void EnsureDirectionalLight()
        {
            if (GameObject.Find("Directional Light") != null) return;

            var dirGo = new GameObject("Directional Light");
            dirGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var dirLight = dirGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.intensity = 1.0f;
        }

        // --- Helper ProBuilder Geometry (Exact Min/Max Bounds, Zero Overlap) ---

        private static void AddWallX(Transform parent, string name, float xMin, float xMax, float zCenter, float yMin, float yMax, Material mat, List<(string, Bounds)> log)
        {
            if (xMax - xMin <= 0.02f) return;
            AddBox(parent, name, xMin, xMax, yMin, yMax, zCenter - H, zCenter + H, mat, log);
        }

        private static void AddWallZ(Transform parent, string name, float xCenter, float zMin, float zMax, float yMin, float yMax, Material mat, List<(string, Bounds)> log)
        {
            if (zMax - zMin <= 0.02f) return;
            AddBox(parent, name, xCenter - H, xCenter + H, yMin, yMax, zMin, zMax, mat, log);
        }

        private static void AddWallXWithDoor(Transform parent, string name, float xMin, float xMax, float zCenter, float yMin, float yMax, float doorCenterX, Material mat, List<(string, Bounds)> log)
        {
            float halfDoor = DoorW * 0.5f;
            AddWallX(parent, name + "_L", xMin, doorCenterX - halfDoor, zCenter, yMin, yMax, mat, log);
            AddWallX(parent, name + "_R", doorCenterX + halfDoor, xMax, zCenter, yMin, yMax, mat, log);
            if (yMax - (yMin + DoorH) > 0.02f)
            {
                AddWallX(parent, name + "_Top", doorCenterX - halfDoor, doorCenterX + halfDoor, zCenter, yMin + DoorH, yMax, mat, log);
            }
        }

        private static void AddWallZWithDoor(Transform parent, string name, float xCenter, float zMin, float zMax, float yMin, float yMax, float doorCenterZ, Material mat, List<(string, Bounds)> log)
        {
            float halfDoor = DoorW * 0.5f;
            AddWallZ(parent, name + "_S", xCenter, zMin, doorCenterZ - halfDoor, yMin, yMax, mat, log);
            AddWallZ(parent, name + "_N", xCenter, doorCenterZ + halfDoor, zMax, yMin, yMax, mat, log);
            if (yMax - (yMin + DoorH) > 0.02f)
            {
                AddWallZ(parent, name + "_Top", xCenter, doorCenterZ - halfDoor, doorCenterZ + halfDoor, yMin + DoorH, yMax, mat, log);
            }
        }

        private static GameObject AddBox(Transform parent, string name, float xMin, float xMax, float yMin, float yMax, float zMin, float zMax, Material mat, List<(string, Bounds)> log)
        {
            var size = new Vector3(xMax - xMin, yMax - yMin, zMax - zMin);
            var center = new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, (zMin + zMax) * 0.5f);

            var pb = ShapeGenerator.GenerateCube(PivotLocation.Center, size);
            pb.gameObject.name = name;
            pb.transform.SetParent(parent, false);
            pb.transform.position = center;
            pb.ToMesh();
            pb.Refresh();

            var renderer = pb.GetComponent<MeshRenderer>();
            if (renderer != null && mat != null) renderer.sharedMaterial = mat;

            if (pb.GetComponent<Collider>() == null) pb.gameObject.AddComponent<MeshCollider>();
            pb.gameObject.isStatic = true;

            log.Add((name, new Bounds(center, size)));
            return pb.gameObject;
        }

        private static GameObject CreateProBuilderStair(Transform parent, string name, Vector3 center, Vector3 size, int steps, float rotY, Material mat, List<(string, Bounds)> log)
        {
            var pb = ShapeGenerator.GenerateStair(PivotLocation.Center, size, steps, true);
            pb.gameObject.name = name;
            pb.transform.SetParent(parent, false);
            pb.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, rotY, 0f));
            pb.ToMesh();
            pb.Refresh();

            var renderer = pb.GetComponent<MeshRenderer>();
            if (renderer != null && mat != null) renderer.sharedMaterial = mat;

            if (pb.GetComponent<Collider>() == null) pb.gameObject.AddComponent<MeshCollider>();
            pb.gameObject.isStatic = true;

            var worldSize = Mathf.Abs(Mathf.Round(rotY) % 180f) > 1f
                ? new Vector3(size.z, size.y, size.x)
                : size;
            log.Add((name, new Bounds(center, worldSize)));
            return pb.gameObject;
        }

        private static int AuditOverlaps(List<(string name, Bounds bounds)> items)
        {
            const float eps = 0.02f;
            int count = 0;
            for (int i = 0; i < items.Count; i++)
            {
                var a = items[i].bounds;
                for (int j = i + 1; j < items.Count; j++)
                {
                    var b = items[j].bounds;
                    float ox = Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x);
                    float oy = Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y);
                    float oz = Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z);
                    if (ox > eps && oy > eps && oz > eps)
                    {
                        count++;
                        Debug.LogWarning($"[Overlap #{count}] {items[i].name} <-> {items[j].name} ({ox:F2} x {oy:F2} x {oz:F2})");
                    }
                }
            }
            return count;
        }

        private sealed class BlockoutMaterials
        {
            public Material Floor;
            public Material Wall;
            public Material Ceiling;
            public Material Stair;
        }

        private static BlockoutMaterials EnsureBlockoutMaterials()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Blockout");

            // Ambil tekstur grid bawaan ProBuilder (1 kotak = 1 meter) agar skala blockout langsung terbaca
            var gridTex = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Packages/com.unity.probuilder/Content/Resources/Textures/GridBox_Default.png");
            if (gridTex == null && BuiltinMaterials.defaultMaterial != null)
            {
                gridTex = BuiltinMaterials.defaultMaterial.mainTexture as Texture2D;
            }

            return new BlockoutMaterials
            {
                Floor = GetOrCreateMat("Mat_Blockout_Floor", new Color(0.72f, 0.76f, 0.80f), gridTex),
                Wall = GetOrCreateMat("Mat_Blockout_Wall", new Color(0.95f, 0.94f, 0.91f), gridTex),
                Ceiling = GetOrCreateMat("Mat_Blockout_Ceiling", new Color(0.55f, 0.58f, 0.62f), gridTex),
                Stair = GetOrCreateMat("Mat_Blockout_Stair", new Color(0.88f, 0.78f, 0.66f), gridTex)
            };
        }

        private static Material GetOrCreateMat(string name, Color color, Texture2D gridTex)
        {
            var path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (gridTex != null)
            {
                mat.mainTexture = gridTex;
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", gridTex);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
