using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.AI.Navigation;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using GahyeonCon.AI;
using GahyeonCon.Core;
using GahyeonCon.Interactables;
using GahyeonCon.Player;
using GahyeonCon.UI;

namespace GahyeonCon.Editor
{
    [InitializeOnLoad]
    public static class DepartmentSceneBuilder
    {
        static DepartmentSceneBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                bool needsBuild = !File.Exists(ScenePath)
                    || File.GetLastWriteTimeUtc(LayoutJsonPath) > File.GetLastWriteTimeUtc(ScenePath)
                    || File.GetLastWriteTimeUtc("Assets/Scripts/Editor/DepartmentSceneBuilder.cs") > File.GetLastWriteTimeUtc(ScenePath);

                if (needsBuild)
                {
                    BuildSceneInternal();
                    AssetDatabase.SaveAssets();
                    Debug.Log("[DepartmentSceneBuilder] 4F 씬(문·게시판·JSON 구조)이 자동으로 최신화되었습니다!");
                }
            };
        }
        // 전역 스케일 조절 변수 (JSON 기준 100 x 68 -> 0.5f 적용 시 50m x 34m)
        public static float mapScale = 0.5f;

        private const float WallHeight = 3.4f;
        private const float WallThickness = 0.20f;
        private const float DoorWidth = 1.55f;
        private const float DoorHeight = 2.3f;
        private const float EdgeEpsilon = 0.12f;

        private static readonly HashSet<string> _placedWallKeys = new HashSet<string>();

        private const string LayoutJsonPath = "Assets/Data/Department4F_Layout.json";
        private const string ScenePath = "Assets/Scenes/Department4F.unity";
        private const string MaterialsDir = "Assets/Materials";
        private const string KoreanFontPath = "Assets/Fonts/AppleGothic.ttf";
        private const string KoreanTmpAssetPath = "Assets/Fonts/KoreanTMP.asset";

        private static TMP_FontAsset _koreanTmpFont;

        [Serializable]
        private class LayoutMeta
        {
            public string aspectRatio;
            public float totalWidth;
            public float totalDepth;
            public string origin;
        }

        [Serializable]
        private class RoomData
        {
            public string id;
            public string name;
            public string type;
            public float x;
            public float z;
            public float w;
            public float d;
        }

        [Serializable]
        private class CorridorData
        {
            public string id;
            public string name;
            public float x;
            public float z;
            public float w;
            public float d;
        }

        [Serializable]
        private class DepartmentLayoutData
        {
            public LayoutMeta meta;
            public List<RoomData> rooms;
            public List<CorridorData> corridors;
        }

        private struct RectBounds
        {
            public float minX, maxX, minZ, maxZ;
            public float Width => maxX - minX;
            public float Depth => maxZ - minZ;
            public Vector2 Center => new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);

            public static RectBounds FromRaw(float x, float z, float w, float d, float scale)
            {
                return new RectBounds
                {
                    minX = x * scale,
                    maxX = (x + w) * scale,
                    minZ = z * scale,
                    maxZ = (z + d) * scale
                };
            }
        }

        private enum WallSide { North, South, East, West }

        [MenuItem("GahyeonCon/Build 4F Department Scene")]
        public static void BuildSceneMenu()
        {
            BuildSceneInternal();
            Debug.Log("[DepartmentSceneBuilder] JSON 기반 4F 씬 빌드 완료!");
        }

        public static void BuildSceneBatch()
        {
            BuildSceneInternal();
            AssetDatabase.SaveAssets();
        }

        private static void BuildSceneInternal()
        {
            if (!File.Exists(LayoutJsonPath))
            {
                Debug.LogError($"[DepartmentSceneBuilder] JSON 파일을 찾을 수 없습니다: {LayoutJsonPath}");
                return;
            }

            DepartmentLayoutData layout = JsonUtility.FromJson<DepartmentLayoutData>(File.ReadAllText(LayoutJsonPath));
            if (layout == null || layout.rooms == null || layout.corridors == null)
            {
                Debug.LogError("[DepartmentSceneBuilder] JSON 파싱 실패");
                return;
            }

            EnsureFolder("Assets/Scenes");
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/Fonts");
            EnsureFolder("Assets/Textures");
            _koreanTmpFont = GetOrCreateKoreanTmpFont();
            _placedWallKeys.Clear();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Materials (Type-colored + textured)
            Material corridorFloorMat = CreateTexturedMat("CorridorFloorMat", ProceduralTextureGenerator.GetOrCreateFloorTileTexture(), Color.white, 0.05f, 0.55f, new Vector2(2f, 2f));
            Material labFloorMat = CreateTexturedMat("LabFloorMat", ProceduralTextureGenerator.GetOrCreateFloorTileTexture(), new Color(0.80f, 0.94f, 0.78f), 0.05f, 0.45f, new Vector2(2f, 2f));
            Material officeFloorMat = CreateTexturedMat("OfficeFloorMat", ProceduralTextureGenerator.GetOrCreateFloorTileTexture(), new Color(0.98f, 0.94f, 0.76f), 0.05f, 0.45f, new Vector2(2f, 2f));
            Material utilityFloorMat = CreateTexturedMat("UtilityFloorMat", ProceduralTextureGenerator.GetOrCreateFloorTileTexture(), new Color(0.82f, 0.83f, 0.85f), 0.05f, 0.40f, new Vector2(2f, 2f));

            Material ceilingMat = CreateTexturedMat("CeilingGridMat", ProceduralTextureGenerator.GetOrCreateCeilingGridTexture(), Color.white, 0f, 0.15f, new Vector2(3f, 3f));
            Material wallCorridorMat = CreateTexturedMat("CorridorWallMat", ProceduralTextureGenerator.GetOrCreateWallTexture(), new Color(0.96f, 0.96f, 0.95f), 0f, 0.2f, new Vector2(2f, 1f));
            Material wallLabMat = CreateTexturedMat("LabWallMat", ProceduralTextureGenerator.GetOrCreateWallTexture(), new Color(0.82f, 0.93f, 0.80f), 0f, 0.2f, new Vector2(2f, 1f));
            Material wallOfficeMat = CreateTexturedMat("OfficeWallMat", ProceduralTextureGenerator.GetOrCreateWallTexture(), new Color(0.98f, 0.92f, 0.75f), 0f, 0.2f, new Vector2(2f, 1f));
            Material wallUtilityMat = CreateTexturedMat("UtilityWallMat", ProceduralTextureGenerator.GetOrCreateWallTexture(), new Color(0.82f, 0.83f, 0.86f), 0f, 0.25f, new Vector2(2f, 1f));

            Material doorMat = CreateTexturedMat("WoodDoorMat", ProceduralTextureGenerator.GetOrCreateWoodDoorTexture(), Color.white, 0.05f, 0.42f, Vector2.one);
            Material elevatorMat = CreateTexturedMat("ElevatorMetalMat", ProceduralTextureGenerator.GetOrCreateBrushedMetalTexture(), new Color(0.86f, 0.89f, 0.93f), 0.85f, 0.68f, new Vector2(2f, 2f));
            Material doorFrameMat = CreateSolidMat("DoorFrameMat", new Color(0.28f, 0.22f, 0.18f), 0.1f, 0.4f);
            Material handleMat = CreateSolidMat("MetalHandleMat", new Color(0.82f, 0.84f, 0.86f), 0.9f, 0.75f);
            Material glassMat = CreateGlassMat("WindowGlassMat", new Color(0.65f, 0.85f, 0.98f, 0.35f));
            Material descenderMat = CreateSolidMat("DescenderRedMat", new Color(0.85f, 0.16f, 0.14f), 0.3f, 0.55f);
            Material lightPanelMat = CreateEmissiveMat("CeilingLightPanelMat", new Color(1f, 0.98f, 0.92f), 2.0f);
            Material signPlateMat = CreateSolidMat("SignPlateMat", new Color(0.16f, 0.22f, 0.32f), 0.2f, 0.4f);

            Material profSuitMat = CreateSolidMat("ProfessorSuitMat", new Color(0.18f, 0.22f, 0.32f), 0.05f, 0.25f);
            Material profShirtMat = CreateSolidMat("ProfessorShirtMat", new Color(0.94f, 0.94f, 0.96f), 0f, 0.2f);
            Material profSkinMat = CreateSolidMat("ProfessorSkinMat", new Color(0.92f, 0.76f, 0.64f), 0f, 0.3f);
            Material profHairMat = CreateSolidMat("ProfessorHairMat", new Color(0.20f, 0.18f, 0.17f), 0.05f, 0.2f);
            Material groundOutsideMat = CreateSolidMat("OutsideGroundMat", new Color(0.32f, 0.45f, 0.30f), 0f, 0.1f);

            GameObject mapRoot = new GameObject("Department4F_Map");
            GameObject roomsRoot = new GameObject("Rooms");
            roomsRoot.transform.SetParent(mapRoot.transform);
            GameObject corridorsRoot = new GameObject("Corridors");
            corridorsRoot.transform.SetParent(mapRoot.transform);

            // Convert all rooms & corridors to world-space RectBounds
            List<RectBounds> roomRects = new List<RectBounds>();
            foreach (var r in layout.rooms)
                roomRects.Add(RectBounds.FromRaw(r.x, r.z, r.w, r.d, mapScale));

            List<RectBounds> corridorRects = new List<RectBounds>();
            foreach (var c in layout.corridors)
                corridorRects.Add(RectBounds.FromRaw(c.x, c.z, c.w, c.d, mapScale));

            ElevatorController elevatorCtrl = null;
            Button startButton = null;
            Vector3 playerSpawnPos = Vector3.zero;
            Quaternion playerSpawnRot = Quaternion.Euler(0f, -90f, 0f);

            // 1. Build Rooms
            for (int i = 0; i < layout.rooms.Count; i++)
            {
                RoomData r = layout.rooms[i];
                RectBounds rb = roomRects[i];

                Material rFloorMat = GetRoomFloorMat(r.type, labFloorMat, officeFloorMat, utilityFloorMat);
                Material rWallMat = GetRoomWallMat(r.type, wallLabMat, wallOfficeMat, wallUtilityMat);

                if (r.id == "elevator")
                {
                    elevatorCtrl = BuildElevatorRoom(roomsRoot.transform, r, rb, elevatorMat, utilityFloorMat, ceilingMat, signPlateMat, out startButton, out playerSpawnPos);
                    continue;
                }

                if (r.id == "stairs_right")
                {
                    // 복도 끝 우측 계단을 없애고 탈출 창문 + 완강기 공간으로 생성
                    BuildEscapeBay(roomsRoot.transform, r, rb, corridorFloorMat, ceilingMat, wallCorridorMat, handleMat, glassMat, descenderMat, signPlateMat, groundOutsideMat);
                    continue;
                }

                BuildJsonRoom(
                    roomsRoot.transform, r, rb, corridorRects,
                    rFloorMat, ceilingMat, rWallMat, doorMat, doorFrameMat, handleMat, signPlateMat,
                    profSuitMat, profShirtMat, profSkinMat, profHairMat);
            }

            // 2. Build Corridors (floors + ceilings + boundary walls only where bordering void)
            List<RectBounds> allWalkableAndRooms = new List<RectBounds>();
            allWalkableAndRooms.AddRange(roomRects);
            allWalkableAndRooms.AddRange(corridorRects);

            for (int i = 0; i < layout.corridors.Count; i++)
            {
                CorridorData c = layout.corridors[i];
                RectBounds cb = corridorRects[i];
                BuildJsonCorridor(corridorsRoot.transform, c, cb, allWalkableAndRooms, corridorFloorMat, ceilingMat, wallCorridorMat, lightPanelMat);
            }

            // 3. Build Bulletin Board on the West wall facing the Elevator (x = 15.5 * mapScale)
            BuildBulletinBoard(mapRoot.transform, new Vector3(15.5f * mapScale + WallThickness * 0.5f + 0.02f, 1.70f, 41.2f * mapScale), doorMat, elevatorMat, descenderMat, handleMat);

            // 3.5. Build Shootable Targets & Destructible Hallway Obstacles
            BuildTargetsAndObstacles(mapRoot.transform, doorMat, descenderMat, handleMat);

            // 4. Bake NavMesh using PhysicsColliders (temporarily disable door, frame, and obstacle colliders during bake)
            List<Collider> disabledDuringBake = new List<Collider>();
            foreach (var col in mapRoot.GetComponentsInChildren<Collider>())
            {
                if (col.gameObject.name.StartsWith("Door") ||
                    col.gameObject.name.StartsWith("Frame") ||
                    col.GetComponentInParent<DestructibleObstacle>() != null ||
                    col.GetComponentInParent<ShootableTarget>() != null)
                {
                    if (col.enabled)
                    {
                        col.enabled = false;
                        disabledDuringBake.Add(col);
                    }
                }
            }

            NavMeshSurface navSurface = mapRoot.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.Children;
            navSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navSurface.overrideVoxelSize = true;
            navSurface.voxelSize = 0.06f;
            navSurface.BuildNavMesh();

            foreach (var col in disabledDuringBake)
            {
                if (col != null) col.enabled = true;
            }

            // 4. Spawn Player inside Elevator
            PlayerRigController playerRig = BuildPlayerRig(playerSpawnPos, playerSpawnRot, out Camera rearviewCam);

            // 5. HUD + EventSystem + GameManager
            HUDController hud = BuildHUD(rearviewCam);
            EnsureEventSystem();

            GameObject gmObj = new GameObject("GameManager");
            GameManager gm = gmObj.AddComponent<GameManager>();
            gm.SetReferences(elevatorCtrl, playerRig, hud);

            if (startButton != null && elevatorCtrl != null)
            {
                UnityEditor.Events.UnityEventTools.AddPersistentListener(startButton.onClick, elevatorCtrl.OnStartButtonPressed);
            }

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
        }

        private static void BuildJsonRoom(
            Transform parent, RoomData room, RectBounds rb, List<RectBounds> corridors,
            Material floorMat, Material ceilingMat, Material wallMat,
            Material doorMat, Material frameMat, Material handleMat, Material signPlateMat,
            Material suitMat, Material shirtMat, Material skinMat, Material hairMat)
        {
            GameObject roomObj = new GameObject($"Room_{room.id}_{room.name}");
            roomObj.transform.SetParent(parent);

            Vector2 center = rb.Center;
            CreateBox("Floor", roomObj.transform, new Vector3(center.x, -0.1f, center.y), new Vector3(rb.Width, 0.2f, rb.Depth), floorMat);
            CreateBox("Ceiling", roomObj.transform, new Vector3(center.x, WallHeight + 0.1f, center.y), new Vector3(rb.Width, 0.2f, rb.Depth), ceilingMat);

            // Room name label at center (hovering clearly inside the room)
            CreateSignText(roomObj.transform, room.name, new Vector3(center.x, 2.3f, center.y), Quaternion.Euler(90f, 0f, 0f), 3.0f, new Color(0.15f, 0.15f, 0.18f));

            bool isProfOffice = room.id == "prof_kim" || room.id == "prof_oh" || room.id == "prof_do" || room.id == "prof_park";
            ProfessorAI profAI = null;
            if (isProfOffice)
            {
                float speedMult = 1.0f;
                bool sealSprint = false;
                if (room.id == "prof_kim") speedMult = 0.65f;       // 속도 1단계
                else if (room.id == "prof_oh") speedMult = 0.85f;   // 속도 2단계
                else if (room.id == "prof_do") speedMult = 1.00f;   // 속도 3단계 (최대)
                else if (room.id == "prof_park") { speedMult = 1.00f; sealSprint = true; } // 속도 3단계 + 달리기 봉인

                Vector3 exitPoint = new Vector3(center.x, 0f, rb.maxZ + 1.1f);
                profAI = BuildDetailedProfessor(roomObj.transform, room.name, new Vector3(center.x, 0f, center.y), exitPoint, speedMult, sealSprint, suitMat, shirtMat, skinMat, hairMat);
            }

            // Spawn 1 Descender Part inside each of the 4 empty offices (빈 연구실 1~4)
            if (room.id == "prof_empty_1") BuildDescenderPart(roomObj.transform, "완강기 로프", new Vector3(center.x, 0f, center.y - 1.0f), new Color(0.95f, 0.78f, 0.2f));
            else if (room.id == "prof_empty_2") BuildDescenderPart(roomObj.transform, "완강기 도르래", new Vector3(center.x, 0f, center.y - 1.0f), new Color(0.25f, 0.85f, 0.95f));
            else if (room.id == "prof_empty_3") BuildDescenderPart(roomObj.transform, "완강기 안전벨트", new Vector3(center.x, 0f, center.y - 1.0f), new Color(0.95f, 0.35f, 0.25f));
            else if (room.id == "prof_empty_4") BuildDescenderPart(roomObj.transform, "완강기 고정 고리", new Vector3(center.x, 0f, center.y - 1.0f), new Color(0.35f, 0.95f, 0.45f));

            // Build 4 walls centered on exact boundary lines (watertight corners + deduplicated shared walls)
            BuildRoomEdge(roomObj.transform, WallSide.North, rb, rb.maxZ, corridors, room.name, isProfOffice, profAI, wallMat, doorMat, frameMat, handleMat, signPlateMat);
            BuildRoomEdge(roomObj.transform, WallSide.South, rb, rb.minZ, corridors, room.name, isProfOffice, profAI, wallMat, doorMat, frameMat, handleMat, signPlateMat);
            BuildRoomEdge(roomObj.transform, WallSide.East, rb, rb.maxX, corridors, room.name, isProfOffice, profAI, wallMat, doorMat, frameMat, handleMat, signPlateMat);
            BuildRoomEdge(roomObj.transform, WallSide.West, rb, rb.minX, corridors, room.name, isProfOffice, profAI, wallMat, doorMat, frameMat, handleMat, signPlateMat);
        }

        private static void BuildRoomEdge(
            Transform parent, WallSide side, RectBounds rb, float wallCoord, List<RectBounds> corridors,
            string roomName, bool isProfOffice, ProfessorAI profAI,
            Material wallMat, Material doorMat, Material frameMat, Material handleMat, Material signPlateMat)
        {
            bool horizontal = (side == WallSide.North || side == WallSide.South);
            float edgeMin = horizontal ? rb.minX : rb.minZ;
            float edgeMax = horizontal ? rb.maxX : rb.maxZ;
            float edgePos = (side == WallSide.North) ? rb.maxZ : (side == WallSide.South) ? rb.minZ : (side == WallSide.East) ? rb.maxX : rb.minX;

            // Find touching corridor with largest overlap
            float bestOverlap = 0f;
            float bestCenter = 0f;
            foreach (var c in corridors)
            {
                float corrEdge = (side == WallSide.North) ? c.minZ : (side == WallSide.South) ? c.maxZ : (side == WallSide.East) ? c.minX : c.maxX;
                if (Mathf.Abs(edgePos - corrEdge) > EdgeEpsilon) continue;

                float cMin = horizontal ? c.minX : c.minZ;
                float cMax = horizontal ? c.maxX : c.maxZ;
                float oMin = Mathf.Max(edgeMin, cMin);
                float oMax = Mathf.Min(edgeMax, cMax);
                float overlap = oMax - oMin;
                if (overlap > bestOverlap)
                {
                    bestOverlap = overlap;
                    bestCenter = (oMin + oMax) * 0.5f;
                }
            }

            if (bestOverlap < DoorWidth)
            {
                // Solid watertight wall (deduplicated across shared boundaries, extended by WallThickness at corners)
                string wallKey = $"{(horizontal ? "H" : "V")}_{Mathf.RoundToInt(wallCoord * 20f)}_{Mathf.RoundToInt(edgeMin * 20f)}_{Mathf.RoundToInt(edgeMax * 20f)}";
                if (!_placedWallKeys.Add(wallKey)) return;

                float fullLen = (edgeMax - edgeMin) + WallThickness;
                Vector3 pos = horizontal
                    ? new Vector3((edgeMin + edgeMax) * 0.5f, WallHeight / 2f, wallCoord)
                    : new Vector3(wallCoord, WallHeight / 2f, (edgeMin + edgeMax) * 0.5f);
                Vector3 scale = horizontal
                    ? new Vector3(fullLen, WallHeight, WallThickness)
                    : new Vector3(WallThickness, WallHeight, fullLen);
                CreateBox($"Wall_{side}", parent, pos, scale, wallMat);
                return;
            }

            // Wall with 1.2m Doorway at bestCenter (extended by WallThickness * 0.5f at outer corners for seamless joints)
            float halfThick = WallThickness * 0.5f;
            float seg1Len = (bestCenter - DoorWidth * 0.5f) - (edgeMin - halfThick);
            float seg2Len = (edgeMax + halfThick) - (bestCenter + DoorWidth * 0.5f);

            if (horizontal)
            {
                if (seg1Len > 0.04f)
                    CreateBox($"Wall_{side}_L", parent, new Vector3((edgeMin - halfThick) + seg1Len * 0.5f, WallHeight / 2f, wallCoord), new Vector3(seg1Len, WallHeight, WallThickness), wallMat);
                if (seg2Len > 0.04f)
                    CreateBox($"Wall_{side}_R", parent, new Vector3((edgeMax + halfThick) - seg2Len * 0.5f, WallHeight / 2f, wallCoord), new Vector3(seg2Len, WallHeight, WallThickness), wallMat);

                CreateBox($"Wall_{side}_Top", parent, new Vector3(bestCenter, DoorHeight + (WallHeight - DoorHeight) * 0.5f, wallCoord), new Vector3(DoorWidth, WallHeight - DoorHeight, WallThickness), wallMat);

                // Frame
                CreateBox($"Frame_{side}_L", parent, new Vector3(bestCenter - DoorWidth * 0.5f + 0.04f, DoorHeight * 0.5f, wallCoord), new Vector3(0.08f, DoorHeight, WallThickness + 0.04f), frameMat);
                CreateBox($"Frame_{side}_R", parent, new Vector3(bestCenter + DoorWidth * 0.5f - 0.04f, DoorHeight * 0.5f, wallCoord), new Vector3(0.08f, DoorHeight, WallThickness + 0.04f), frameMat);
                CreateBox($"Frame_{side}_Top", parent, new Vector3(bestCenter, DoorHeight - 0.04f, wallCoord), new Vector3(DoorWidth, 0.08f, WallThickness + 0.04f), frameMat);

                // Door + Pivot
                float panelWidth = DoorWidth - 0.12f;
                GameObject pivot = new GameObject($"DoorPivot_{side}");
                pivot.transform.SetParent(parent);
                pivot.transform.position = new Vector3(bestCenter - panelWidth * 0.5f, 0f, wallCoord);

                GameObject doorMesh = CreateLocalBox($"Door_{side}", pivot.transform, new Vector3(panelWidth * 0.5f, DoorHeight * 0.5f - 0.02f, 0f), new Vector3(panelWidth, DoorHeight - 0.06f, 0.07f), doorMat);
                float handleZ = (side == WallSide.North) ? 0.055f : -0.055f;
                CreateLocalBox("Handle", doorMesh.transform, new Vector3(0.36f, -0.08f, handleZ), new Vector3(0.14f, 0.04f, 0.05f), handleMat);

                if (isProfOffice && profAI != null)
                {
                    ProfessorDoorInteractable interact = doorMesh.AddComponent<ProfessorDoorInteractable>();
                    interact.Configure(roomName, pivot.transform, profAI);
                }
                else
                {
                    NormalDoorInteractable normalDoor = doorMesh.AddComponent<NormalDoorInteractable>();
                    normalDoor.Configure(roomName, pivot.transform);
                }

                float signZ = wallCoord + ((side == WallSide.North) ? (WallThickness * 0.5f + 0.03f) : -(WallThickness * 0.5f + 0.03f));
                Quaternion signRot = (side == WallSide.North) ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
                CreateMountedSign(parent, roomName, new Vector3(bestCenter, 2.75f, signZ), signRot, signPlateMat);
            }
            else
            {
                if (seg1Len > 0.04f)
                    CreateBox($"Wall_{side}_1", parent, new Vector3(wallCoord, WallHeight / 2f, (edgeMin - halfThick) + seg1Len * 0.5f), new Vector3(WallThickness, WallHeight, seg1Len), wallMat);
                if (seg2Len > 0.04f)
                    CreateBox($"Wall_{side}_2", parent, new Vector3(wallCoord, WallHeight / 2f, (edgeMax + halfThick) - seg2Len * 0.5f), new Vector3(WallThickness, WallHeight, seg2Len), wallMat);

                CreateBox($"Wall_{side}_Top", parent, new Vector3(wallCoord, DoorHeight + (WallHeight - DoorHeight) * 0.5f, bestCenter), new Vector3(WallThickness, WallHeight - DoorHeight, DoorWidth), wallMat);

                CreateBox($"Frame_{side}_1", parent, new Vector3(wallCoord, DoorHeight * 0.5f, bestCenter - DoorWidth * 0.5f + 0.04f), new Vector3(WallThickness + 0.04f, DoorHeight, 0.08f), frameMat);
                CreateBox($"Frame_{side}_2", parent, new Vector3(wallCoord, DoorHeight * 0.5f, bestCenter + DoorWidth * 0.5f - 0.04f), new Vector3(WallThickness + 0.04f, DoorHeight, 0.08f), frameMat);
                CreateBox($"Frame_{side}_Top", parent, new Vector3(wallCoord, DoorHeight - 0.04f, bestCenter), new Vector3(WallThickness + 0.04f, 0.08f, DoorWidth), frameMat);

                float panelWidth = DoorWidth - 0.12f;
                GameObject pivot = new GameObject($"DoorPivot_{side}");
                pivot.transform.SetParent(parent);
                pivot.transform.position = new Vector3(wallCoord, 0f, bestCenter - panelWidth * 0.5f);

                GameObject doorMesh = CreateLocalBox($"Door_{side}", pivot.transform, new Vector3(0f, DoorHeight * 0.5f - 0.02f, panelWidth * 0.5f), new Vector3(0.07f, DoorHeight - 0.06f, panelWidth), doorMat);
                float handleX = (side == WallSide.East) ? 0.055f : -0.055f;
                CreateLocalBox("Handle", doorMesh.transform, new Vector3(handleX, -0.08f, 0.36f), new Vector3(0.05f, 0.04f, 0.14f), handleMat);

                if (isProfOffice && profAI != null)
                {
                    ProfessorDoorInteractable interact = doorMesh.AddComponent<ProfessorDoorInteractable>();
                    interact.Configure(roomName, pivot.transform, profAI);
                }
                else
                {
                    NormalDoorInteractable normalDoor = doorMesh.AddComponent<NormalDoorInteractable>();
                    normalDoor.Configure(roomName, pivot.transform);
                }

                float signX = wallCoord + ((side == WallSide.East) ? (WallThickness * 0.5f + 0.03f) : -(WallThickness * 0.5f + 0.03f));
                Quaternion signRot = (side == WallSide.East) ? Quaternion.Euler(0f, -90f, 0f) : Quaternion.Euler(0f, 90f, 0f);
                CreateMountedSign(parent, roomName, new Vector3(signX, 2.75f, bestCenter), signRot, signPlateMat);
            }
        }

        private static void BuildJsonCorridor(
            Transform parent, CorridorData c, RectBounds cb, List<RectBounds> allBoxes,
            Material floorMat, Material ceilingMat, Material wallMat, Material lightPanelMat)
        {
            GameObject corrObj = new GameObject($"Corridor_{c.id}_{c.name}");
            corrObj.transform.SetParent(parent);

            Vector2 center = cb.Center;
            CreateBox("Floor", corrObj.transform, new Vector3(center.x, -0.1f, center.y), new Vector3(cb.Width, 0.2f, cb.Depth), floorMat);
            CreateBox("Ceiling", corrObj.transform, new Vector3(center.x, WallHeight + 0.1f, center.y), new Vector3(cb.Width, 0.2f, cb.Depth), ceilingMat);

            // Ceiling lights along corridor
            int lightCount = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(cb.Width, cb.Depth) / 7.5f));
            for (int i = 0; i < lightCount; i++)
            {
                float t = (i + 0.5f) / lightCount;
                Vector3 lPos = (cb.Width >= cb.Depth)
                    ? new Vector3(Mathf.Lerp(cb.minX, cb.maxX, t), WallHeight - 0.04f, center.y)
                    : new Vector3(center.x, WallHeight - 0.04f, Mathf.Lerp(cb.minZ, cb.maxZ, t));

                GameObject fixture = CreateBox($"LightPanel_{i}", corrObj.transform, lPos, new Vector3(1.2f, 0.06f, 0.5f), lightPanelMat);
                UnityEngine.Object.DestroyImmediate(fixture.GetComponent<Collider>());
                GameObject lObj = new GameObject($"PointLight_{i}");
                lObj.transform.SetParent(fixture.transform);
                lObj.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                Light l = lObj.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 12f;
                l.intensity = 1.5f;
                l.color = new Color(1f, 0.97f, 0.92f);
            }

            // Build boundary walls ONLY on sub-segments that border VOID (not touching any room or other corridor)
            BuildCorridorVoidWalls(corrObj.transform, WallSide.North, cb, allBoxes, wallMat);
            BuildCorridorVoidWalls(corrObj.transform, WallSide.South, cb, allBoxes, wallMat);
            BuildCorridorVoidWalls(corrObj.transform, WallSide.East, cb, allBoxes, wallMat);
            BuildCorridorVoidWalls(corrObj.transform, WallSide.West, cb, allBoxes, wallMat);
        }

        private static void BuildCorridorVoidWalls(
            Transform parent, WallSide side, RectBounds cb, List<RectBounds> allBoxes, Material wallMat)
        {
            bool horizontal = (side == WallSide.North || side == WallSide.South);
            float edgePos = (side == WallSide.North) ? cb.maxZ : (side == WallSide.South) ? cb.minZ : (side == WallSide.East) ? cb.maxX : cb.minX;
            float start = horizontal ? cb.minX : cb.minZ;
            float end = horizontal ? cb.maxX : cb.maxZ;

            List<Vector2> uncovered = new List<Vector2> { new Vector2(start, end) };

            foreach (var other in allBoxes)
            {
                if (Mathf.Abs(other.minX - cb.minX) < 0.01f && Mathf.Abs(other.maxX - cb.maxX) < 0.01f &&
                    Mathf.Abs(other.minZ - cb.minZ) < 0.01f && Mathf.Abs(other.maxZ - cb.maxZ) < 0.01f)
                    continue;

                float otherEdge = (side == WallSide.North) ? other.minZ : (side == WallSide.South) ? other.maxZ : (side == WallSide.East) ? other.minX : other.maxX;
                if (Mathf.Abs(edgePos - otherEdge) > EdgeEpsilon) continue;

                float oMin = horizontal ? other.minX : other.minZ;
                float oMax = horizontal ? other.maxX : other.maxZ;

                List<Vector2> next = new List<Vector2>();
                foreach (var seg in uncovered)
                {
                    if (oMax <= seg.x || oMin >= seg.y)
                    {
                        next.Add(seg);
                    }
                    else
                    {
                        if (oMin > seg.x) next.Add(new Vector2(seg.x, oMin));
                        if (oMax < seg.y) next.Add(new Vector2(oMax, seg.y));
                    }
                }
                uncovered = next;
            }

            float wallCoord = edgePos;

            foreach (var seg in uncovered)
            {
                float len = (seg.y - seg.x) + WallThickness;
                if (len < 0.1f + WallThickness) continue;
                float mid = (seg.x + seg.y) * 0.5f;
                Vector3 pos = horizontal ? new Vector3(mid, WallHeight / 2f, wallCoord) : new Vector3(wallCoord, WallHeight / 2f, mid);
                Vector3 scale = horizontal ? new Vector3(len, WallHeight, WallThickness) : new Vector3(WallThickness, WallHeight, len);
                CreateBox($"OuterWall_{side}", parent, pos, scale, wallMat);
            }
        }

        private static ElevatorController BuildElevatorRoom(
            Transform parent, RoomData r, RectBounds rb,
            Material elevatorMat, Material floorMat, Material ceilingMat, Material signPlateMat,
            out Button startBtn, out Vector3 spawnPos)
        {
            GameObject root = new GameObject("Elevator_4F");
            root.transform.SetParent(parent);

            Vector2 center = rb.Center;
            CreateBox("Floor", root.transform, new Vector3(center.x, -0.1f, center.y), new Vector3(rb.Width, 0.2f, rb.Depth), floorMat);
            CreateBox("Ceiling", root.transform, new Vector3(center.x, WallHeight + 0.1f, center.y), new Vector3(rb.Width, 0.2f, rb.Depth), ceilingMat);

            float inset = WallThickness * 0.5f;
            CreateBox("Cabin_Back", root.transform, new Vector3(rb.maxX - inset, WallHeight / 2f, center.y), new Vector3(WallThickness, WallHeight, rb.Depth), elevatorMat);
            CreateBox("Cabin_North", root.transform, new Vector3(center.x, WallHeight / 2f, rb.maxZ - inset), new Vector3(rb.Width, WallHeight, WallThickness), elevatorMat);
            CreateBox("Cabin_South", root.transform, new Vector3(center.x, WallHeight / 2f, rb.minZ + inset), new Vector3(rb.Width, WallHeight, WallThickness), elevatorMat);

            // West doorway facing corridor_left_vertical
            float doorOpening = Mathf.Min(1.6f, rb.Depth - 0.3f);
            float sideWallLen = (rb.Depth - doorOpening) * 0.5f;
            if (sideWallLen > 0.05f)
            {
                CreateBox("Cabin_Front_S", root.transform, new Vector3(rb.minX + inset, WallHeight / 2f, rb.minZ + sideWallLen * 0.5f), new Vector3(WallThickness, WallHeight, sideWallLen), elevatorMat);
                CreateBox("Cabin_Front_N", root.transform, new Vector3(rb.minX + inset, WallHeight / 2f, rb.maxZ - sideWallLen * 0.5f), new Vector3(WallThickness, WallHeight, sideWallLen), elevatorMat);
            }
            CreateBox("Cabin_TopHeader", root.transform, new Vector3(rb.minX + inset, DoorHeight + (WallHeight - DoorHeight) * 0.5f, center.y), new Vector3(WallThickness, WallHeight - DoorHeight, doorOpening), elevatorMat);

            float halfDoor = doorOpening * 0.5f;
            GameObject leftDoor = CreateBox("Door_Left", root.transform, new Vector3(rb.minX + inset, DoorHeight * 0.5f, center.y - halfDoor * 0.5f), new Vector3(0.08f, DoorHeight, halfDoor), elevatorMat);
            GameObject rightDoor = CreateBox("Door_Right", root.transform, new Vector3(rb.minX + inset, DoorHeight * 0.5f, center.y + halfDoor * 0.5f), new Vector3(0.08f, DoorHeight, halfDoor), elevatorMat);

            // Elevator Interior Details (Dark Floor Mat, Mirror, Handrails, Ceiling Light, Button Panel, LED Display)
            Material darkFloorMat = CreateSolidMat("ElevatorDarkFloorMat", new Color(0.16f, 0.17f, 0.20f), 0.1f, 0.4f);
            Material mirrorMat = CreateSolidMat("ElevatorMirrorMat", new Color(0.75f, 0.80f, 0.86f), 0.95f, 0.95f);
            Material railMat = CreateSolidMat("ElevatorRailMat", new Color(0.85f, 0.87f, 0.90f), 0.9f, 0.8f);
            Material displayBezelMat = CreateSolidMat("DisplayBezelMat", new Color(0.06f, 0.07f, 0.09f), 0.2f, 0.7f);
            Material elevLightMat = CreateEmissiveMat("ElevatorCeilingLightMat", new Color(1f, 0.98f, 0.90f), 1.8f);
            Material btnGlowMat = CreateEmissiveMat("ElevatorBtnGlowMat", new Color(0.25f, 0.80f, 1.0f), 1.4f);

            // Floor mat & Ceiling light
            CreateBox("Cabin_FloorMat", root.transform, new Vector3(center.x, 0.005f, center.y), new Vector3(rb.Width - 0.3f, 0.01f, rb.Depth - 0.3f), darkFloorMat);
            GameObject elevCeilLight = CreateBox("Cabin_CeilingLight", root.transform, new Vector3(center.x, WallHeight - 0.03f, center.y), new Vector3(1.6f, 0.04f, 1.4f), elevLightMat);
            UnityEngine.Object.DestroyImmediate(elevCeilLight.GetComponent<Collider>());
            GameObject eLightObj = new GameObject("ElevatorPointLight");
            eLightObj.transform.SetParent(elevCeilLight.transform);
            eLightObj.transform.localPosition = new Vector3(0f, -0.4f, 0f);
            Light eLight = eLightObj.AddComponent<Light>();
            eLight.type = LightType.Point;
            eLight.range = 8f;
            eLight.intensity = 1.4f;

            // Back mirror & Stainless handrails
            CreateBox("Cabin_BackMirror", root.transform, new Vector3(rb.maxX - inset - 0.06f, 1.65f, center.y), new Vector3(0.02f, 1.45f, rb.Depth - 0.6f), mirrorMat);
            CreatePart("Handrail_Back", PrimitiveType.Cylinder, root.transform, new Vector3(rb.maxX - inset - 0.14f, 0.92f, center.y), new Vector3(0.04f, (rb.Depth - 0.6f) * 0.5f, 0.04f), railMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            CreatePart("Handrail_South", PrimitiveType.Cylinder, root.transform, new Vector3(center.x, 0.92f, rb.minZ + inset + 0.12f), new Vector3(0.04f, (rb.Width - 0.6f) * 0.5f, 0.04f), railMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            CreatePart("Handrail_North", PrimitiveType.Cylinder, root.transform, new Vector3(center.x, 0.92f, rb.maxZ - inset - 0.12f), new Vector3(0.04f, (rb.Width - 0.6f) * 0.5f, 0.04f), railMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

            // Elevator Button Panel (COP) cleanly on the wall next to the door
            Vector3 copPos = new Vector3(rb.minX + WallThickness + 0.02f, 1.25f, rb.minZ + sideWallLen * 0.45f);
            CreateBox("COP_Panel", root.transform, copPos, new Vector3(0.03f, 0.72f, 0.24f), displayBezelMat);
            for (int f = 0; f < 4; f++)
            {
                CreatePart($"COP_Btn_{f + 1}F", PrimitiveType.Cylinder, root.transform, copPos + new Vector3(0.02f, -0.18f + f * 0.12f, 0f), new Vector3(0.05f, 0.015f, 0.05f), f == 3 ? btnGlowMat : railMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            // LED Floor Display Bezel mounted clearly on the inner wall right above the doorway
            Vector3 dispPos = new Vector3(rb.minX + WallThickness + 0.025f, 2.52f, center.y);
            CreateBox("FloorDisplay_Bezel", root.transform, dispPos, new Vector3(0.04f, 0.34f, 0.96f), displayBezelMat);
            TextMeshPro floorText = CreateSignText(root.transform, "● 1F", dispPos + new Vector3(0.03f, 0f, 0f), Quaternion.Euler(0f, -90f, 0f), 2.8f, new Color(0.25f, 0.92f, 1.0f));
            floorText.fontStyle = FontStyles.Bold;

            CreateMountedSign(root.transform, "엘리베이터 (4F)", new Vector3(rb.minX - 0.05f, 2.75f, center.y), Quaternion.Euler(0f, 90f, 0f), signPlateMat);

            // Title UI inside elevator in front of player
            GameObject titleCanvasObj = new GameObject("TitleCanvas");
            titleCanvasObj.transform.SetParent(root.transform);
            titleCanvasObj.transform.position = new Vector3(rb.minX + 0.55f, 1.58f, center.y);
            titleCanvasObj.transform.rotation = Quaternion.Euler(0f, -90f, 0f);

            Canvas canvas = titleCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            titleCanvasObj.AddComponent<CanvasScaler>();
            titleCanvasObj.AddComponent<GraphicRaycaster>();
            RectTransform rt = titleCanvasObj.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(760f, 500f);
            rt.localScale = Vector3.one * 0.00205f;

            GameObject panel = new GameObject("Panel");
            panel.transform.SetParent(titleCanvasObj.transform, false);
            Image bg = panel.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.11f, 0.18f, 0.94f);
            RectTransform panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            TextMeshProUGUI titleTxt = CreateUiText(panel.transform, "Title", "컴퓨터 공학과 벨튀 탈출 4F", 50, new Vector2(0f, 125f), new Vector2(720f, 95f), Color.white);
            titleTxt.fontStyle = FontStyles.Bold;

            TextMeshProUGUI subTxt = CreateUiText(panel.transform, "Subtitle", "빈 연구실 4곳에서 완강기 부품을 모으고\n교수님 연구실 벨튀 후 복도 끝 창문으로 탈출하세요!\n(VR 트리거 / 마우스 클릭 / Enter)", 25, new Vector2(0f, 10f), new Vector2(700f, 120f), new Color(0.86f, 0.92f, 0.98f));
            subTxt.fontStyle = FontStyles.Bold;

            GameObject btnObj = new GameObject("StartButton");
            btnObj.transform.SetParent(panel.transform, false);
            Image btnImg = btnObj.AddComponent<Image>();
            btnImg.color = new Color(0.18f, 0.62f, 0.95f);
            startBtn = btnObj.AddComponent<Button>();
            RectTransform btnRt = btnObj.GetComponent<RectTransform>();
            btnRt.anchoredPosition = new Vector2(0f, -135f);
            btnRt.sizeDelta = new Vector2(320f, 86f);
            BoxCollider btnCol = btnObj.AddComponent<BoxCollider>();
            btnCol.size = new Vector3(320f, 86f, 20f);
            TextMeshProUGUI btnLbl = CreateUiText(btnObj.transform, "BtnText", "게임 시작", 36, Vector2.zero, new Vector2(300f, 76f), Color.white);
            btnLbl.fontStyle = FontStyles.Bold;

            spawnPos = new Vector3(center.x + 0.6f, 0.05f, center.y);

            ElevatorController ctrl = root.AddComponent<ElevatorController>();
            ctrl.SetReferences(leftDoor.transform, rightDoor.transform, floorText, titleCanvasObj, root.transform);
            return ctrl;
        }

        private static void BuildEscapeBay(
            Transform parent, RoomData r, RectBounds rb,
            Material floorMat, Material ceilingMat, Material wallMat,
            Material handleMat, Material glassMat, Material descenderMat, Material signPlateMat, Material outsideGroundMat)
        {
            GameObject root = new GameObject("EscapeWindow_EndOfHallway");
            root.transform.SetParent(parent);

            Vector2 center = rb.Center;
            CreateBox("Floor", root.transform, new Vector3(center.x, -0.1f, center.y), new Vector3(rb.Width, 0.2f, rb.Depth), floorMat);
            CreateBox("Ceiling", root.transform, new Vector3(center.x, WallHeight + 0.1f, center.y), new Vector3(rb.Width, 0.2f, rb.Depth), ceilingMat);
            CreateBox("Exterior_Ground_1F", root.transform, new Vector3(rb.maxX + 8f, -12.2f, center.y), new Vector3(18f, 0.4f, 24f), outsideGroundMat);

            float inset = WallThickness * 0.5f;
            // North wall (adjacent to corridor_main_horizontal? No, corridor_main_horizontal is at z=25.8, stairs_right maxZ=25.8, so North touches corridor_main_horizontal!)
            // Leave North, West, and South open to the corridors; put the Escape Window on the East outer wall (rb.maxX)!
            float winZ = center.y;
            float winW = Mathf.Min(2.0f, rb.Depth - 0.4f);
            float sideLen = (rb.Depth - winW) * 0.5f;

            CreateBox("Wall_Lower", root.transform, new Vector3(rb.maxX - inset, 0.45f, winZ), new Vector3(WallThickness, 0.9f, rb.Depth), wallMat);
            CreateBox("Wall_Upper", root.transform, new Vector3(rb.maxX - inset, 3.05f, winZ), new Vector3(WallThickness, 0.7f, rb.Depth), wallMat);
            if (sideLen > 0.05f)
            {
                CreateBox("Wall_SideS", root.transform, new Vector3(rb.maxX - inset, 1.8f, rb.minZ + sideLen * 0.5f), new Vector3(WallThickness, 1.8f, sideLen), wallMat);
                CreateBox("Wall_SideN", root.transform, new Vector3(rb.maxX - inset, 1.8f, rb.maxZ - sideLen * 0.5f), new Vector3(WallThickness, 1.8f, sideLen), wallMat);
            }

            CreateBox("WinFrame_Top", root.transform, new Vector3(rb.maxX - inset, 2.7f, winZ), new Vector3(0.22f, 0.08f, winW), handleMat);
            CreateBox("WinFrame_Bot", root.transform, new Vector3(rb.maxX - inset, 0.9f, winZ), new Vector3(0.22f, 0.08f, winW), handleMat);
            GameObject sash = CreateBox("WindowSash", root.transform, new Vector3(rb.maxX - inset, 1.8f, winZ), new Vector3(0.05f, 1.74f, winW - 0.08f), glassMat);

            // 완강기 (Descender)
            CreateBox("Descender_Box", root.transform, new Vector3(rb.maxX - 0.25f, 1.35f, winZ - winW * 0.5f - 0.22f), new Vector3(0.26f, 0.48f, 0.36f), descenderMat);
            CreateBox("Descender_MountArm", root.transform, new Vector3(rb.maxX + 0.2f, 1.15f, winZ - 0.5f), new Vector3(0.85f, 0.06f, 0.06f), handleMat);
            CreatePart("Descender_Reel", PrimitiveType.Cylinder, root.transform, new Vector3(rb.maxX + 0.55f, 1.15f, winZ - 0.5f), new Vector3(0.18f, 0.08f, 0.18f), handleMat);
            CreatePart("Descender_Rope", PrimitiveType.Cylinder, root.transform, new Vector3(rb.maxX + 0.65f, -4.2f, winZ), new Vector3(0.04f, 6.2f, 0.04f), descenderMat);

            CreateMountedSign(root.transform, "비상 탈출 창문\n[완강기]", new Vector3(rb.maxX - 0.22f, 2.98f, winZ), Quaternion.Euler(0f, 90f, 0f), signPlateMat);

            GameObject extPoint = new GameObject("ExteriorStartPoint");
            extPoint.transform.SetParent(root.transform);
            extPoint.transform.position = new Vector3(rb.maxX + 1.0f, 0.2f, winZ);

            EscapeWindowInteractable interactable = sash.AddComponent<EscapeWindowInteractable>();
            interactable.Configure(sash.transform, extPoint.transform);
        }

        private static ProfessorAI BuildDetailedProfessor(
            Transform parent, string profName, Vector3 pos, Vector3 exitPoint, float speedMult, bool sealSprint,
            Material suitMat, Material shirtMat, Material skinMat, Material hairMat)
        {
            GameObject profObj = new GameObject($"Professor_{profName}");
            profObj.transform.SetParent(parent);
            profObj.transform.position = pos;

            GameObject visual = new GameObject("Visual");
            visual.transform.SetParent(profObj.transform);
            visual.transform.localPosition = Vector3.zero;

            CreatePart("Leg_L", PrimitiveType.Capsule, visual.transform, new Vector3(-0.14f, 0.42f, 0f), new Vector3(0.20f, 0.42f, 0.20f), suitMat);
            CreatePart("Leg_R", PrimitiveType.Capsule, visual.transform, new Vector3(0.14f, 0.42f, 0f), new Vector3(0.20f, 0.42f, 0.20f), suitMat);
            CreatePart("Torso", PrimitiveType.Cube, visual.transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.52f, 0.68f, 0.28f), suitMat);
            CreatePart("Shirt_Front", PrimitiveType.Cube, visual.transform, new Vector3(0f, 1.22f, 0.13f), new Vector3(0.16f, 0.42f, 0.04f), shirtMat);
            CreatePart("Arm_L", PrimitiveType.Capsule, visual.transform, new Vector3(-0.34f, 1.10f, 0f), new Vector3(0.15f, 0.34f, 0.15f), suitMat);
            CreatePart("Arm_R", PrimitiveType.Capsule, visual.transform, new Vector3(0.34f, 1.10f, 0f), new Vector3(0.15f, 0.34f, 0.15f), suitMat);
            CreatePart("Head", PrimitiveType.Sphere, visual.transform, new Vector3(0f, 1.66f, 0f), new Vector3(0.32f, 0.36f, 0.32f), skinMat);
            CreatePart("Hair", PrimitiveType.Sphere, visual.transform, new Vector3(0f, 1.74f, -0.03f), new Vector3(0.34f, 0.24f, 0.33f), hairMat);
            CreatePart("Glasses", PrimitiveType.Cube, visual.transform, new Vector3(0f, 1.68f, 0.155f), new Vector3(0.24f, 0.06f, 0.03f), hairMat);

            NavMeshAgent agent = profObj.AddComponent<NavMeshAgent>();
            agent.radius = 0.26f;
            agent.height = 1.9f;
            agent.acceleration = 18f;
            agent.angularSpeed = 360f;

            ProfessorAI profAI = profObj.AddComponent<ProfessorAI>();
            profAI.Configure(profName, visual.transform, exitPoint, speedMult, sealSprint);
            return profAI;
        }

        private static PlayerRigController BuildPlayerRig(Vector3 spawnPos, Quaternion spawnRot, out Camera rearviewCam)
        {
            Camera existingCam = Camera.main;
            if (existingCam != null) UnityEngine.Object.DestroyImmediate(existingCam.gameObject);

            GameObject rigObj = new GameObject("PlayerRig");
            rigObj.transform.position = spawnPos;
            rigObj.transform.rotation = spawnRot;

            CharacterController cc = rigObj.AddComponent<CharacterController>();
            cc.height = 1.75f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            GameObject camOffset = new GameObject("CameraOffset");
            camOffset.transform.SetParent(rigObj.transform, false);
            camOffset.transform.localPosition = new Vector3(0f, 1.6f, 0f);

            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(camOffset.transform, false);
            Camera cam = camObj.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            camObj.AddComponent<AudioListener>();

            // Official XR Origin component for OpenXR / Meta Quest 2
            XROrigin xrOrigin = rigObj.AddComponent<XROrigin>();
            xrOrigin.Origin = rigObj;
            xrOrigin.CameraFloorOffsetObject = camOffset;
            xrOrigin.Camera = cam;
            xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            xrOrigin.CameraYOffset = 1.6f;

            // Rearview Mirror Camera attached behind player's head
            GameObject rearCamObj = new GameObject("RearviewCamera");
            rearCamObj.transform.SetParent(camOffset.transform, false);
            rearCamObj.transform.localPosition = new Vector3(0f, 0.15f, -0.45f);
            rearCamObj.transform.localRotation = Quaternion.Euler(4f, 180f, 0f);
            rearviewCam = rearCamObj.AddComponent<Camera>();
            rearviewCam.fieldOfView = 72f;
            rearviewCam.nearClipPlane = 0.1f;
            rearviewCam.farClipPlane = 28f;
            rearviewCam.depth = -2;
            rearviewCam.enabled = false;

            Material armSleeveMat = CreateSolidMat("PlayerArmSleeveMat", new Color(0.18f, 0.24f, 0.36f), 0.05f, 0.25f);
            Material armHandMat = CreateSolidMat("PlayerHandSkinMat", new Color(0.92f, 0.76f, 0.64f), 0f, 0.3f);

            // Left Arm (1st-person running swing + VR left controller anchor)
            GameObject leftHand = new GameObject("LeftHandAnchor");
            leftHand.transform.SetParent(camOffset.transform, false);
            leftHand.transform.localPosition = new Vector3(-0.27f, -0.28f, 0.32f);
            CreatePart("LeftArm_Forearm", PrimitiveType.Capsule, leftHand.transform, new Vector3(0f, -0.02f, -0.14f), new Vector3(0.085f, 0.16f, 0.085f), armSleeveMat).transform.localRotation = Quaternion.Euler(78f, 0f, 0f);
            CreatePart("LeftArm_Hand", PrimitiveType.Sphere, leftHand.transform, new Vector3(0f, 0.01f, 0.03f), new Vector3(0.08f, 0.07f, 0.09f), armHandMat);

            GameObject rightHand = new GameObject("RightHandAnchor");
            rightHand.transform.SetParent(camOffset.transform, false);
            rightHand.transform.localPosition = new Vector3(0.25f, -0.25f, 0.35f);
            CreatePart("RightArm_Forearm", PrimitiveType.Capsule, rightHand.transform, new Vector3(0f, -0.04f, -0.16f), new Vector3(0.085f, 0.16f, 0.085f), armSleeveMat).transform.localRotation = Quaternion.Euler(82f, 0f, 0f);
            CreatePart("RightArm_Hand", PrimitiveType.Sphere, rightHand.transform, new Vector3(0f, -0.02f, 0f), new Vector3(0.08f, 0.07f, 0.09f), armHandMat);

            // FPS / VR Blaster Viewmodel
            GameObject blasterRoot = new GameObject("BlasterModel");
            blasterRoot.transform.SetParent(rightHand.transform, false);
            blasterRoot.transform.localPosition = Vector3.zero;
            Material blasterBodyMat = CreateSolidMat("BlasterBodyMat", new Color(0.18f, 0.55f, 0.92f), 0.4f, 0.6f);
            Material blasterAccentMat = CreateSolidMat("BlasterAccentMat", new Color(0.95f, 0.45f, 0.12f), 0.3f, 0.5f);
            CreatePart("Blaster_Body", PrimitiveType.Cube, blasterRoot.transform, new Vector3(0f, 0.02f, 0.06f), new Vector3(0.06f, 0.08f, 0.24f), blasterBodyMat);
            CreatePart("Blaster_Barrel", PrimitiveType.Cylinder, blasterRoot.transform, new Vector3(0f, 0.03f, 0.20f), new Vector3(0.035f, 0.08f, 0.035f), blasterAccentMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            CreatePart("Blaster_Grip", PrimitiveType.Cube, blasterRoot.transform, new Vector3(0f, -0.05f, 0f), new Vector3(0.045f, 0.09f, 0.06f), blasterAccentMat);

            LineRenderer lr = rightHand.AddComponent<LineRenderer>();
            lr.startWidth = 0.012f;
            lr.endWidth = 0.006f;
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.material = CreateEmissiveMat("LaserTracerMat", new Color(0.2f, 0.85f, 1f), 2.5f);

            PlayerRigController controller = rigObj.AddComponent<PlayerRigController>();
            controller.SetReferences(camOffset.transform, cam, rightHand.transform, lr, blasterRoot.transform, leftHand.transform);
            return controller;
        }

        private static HUDController BuildHUD(Camera rearviewCam)
        {
            GameObject canvasObj = new GameObject("HUD_Canvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            canvasObj.AddComponent<GraphicRaycaster>();

            GameObject hudPanel = new GameObject("GameplayHUD");
            hudPanel.transform.SetParent(canvasObj.transform, false);
            RectTransform hudRt = hudPanel.AddComponent<RectTransform>();
            hudRt.anchorMin = Vector2.zero;
            hudRt.anchorMax = Vector2.one;
            hudRt.offsetMin = Vector2.zero;
            hudRt.offsetMax = Vector2.zero;

            // Sprint-Sealed Slow Vignette Overlay (behind HUD elements)
            GameObject sealOverlayObj = new GameObject("SprintSealOverlay", typeof(RectTransform));
            sealOverlayObj.transform.SetParent(hudPanel.transform, false);
            RawImage sealImg = sealOverlayObj.AddComponent<RawImage>();
            sealImg.texture = ProceduralTextureGenerator.GetOrCreateVignetteTexture();
            sealImg.raycastTarget = false;
            CanvasGroup sealGroup = sealOverlayObj.AddComponent<CanvasGroup>();
            sealGroup.blocksRaycasts = false;
            RectTransform sealRt = sealOverlayObj.GetComponent<RectTransform>();
            sealRt.anchorMin = Vector2.zero;
            sealRt.anchorMax = Vector2.one;
            sealRt.offsetMin = Vector2.zero;
            sealRt.offsetMax = Vector2.zero;
            sealOverlayObj.SetActive(false);

            // 1. Top-Left Compact Box: Score, Knock Count, Time
            GameObject topLeftBox = new GameObject("TopLeft_InfoBox");
            topLeftBox.transform.SetParent(hudPanel.transform, false);
            Image topBg = topLeftBox.AddComponent<Image>();
            topBg.color = new Color(0.05f, 0.08f, 0.14f, 0.82f);
            RectTransform topRt = topLeftBox.GetComponent<RectTransform>();
            topRt.anchoredPosition = new Vector2(-440f, 300f);
            topRt.sizeDelta = new Vector2(360f, 84f);

            TextMeshProUGUI scoreTxt = CreateUiText(topLeftBox.transform, "ScoreText", "점수: 0  |  벨튀: 0회", 22, new Vector2(0f, 18f), new Vector2(332f, 36f), Color.white);
            scoreTxt.alignment = TextAlignmentOptions.Left;
            scoreTxt.fontStyle = FontStyles.Bold;

            TextMeshProUGUI timeTxt = CreateUiText(topLeftBox.transform, "TimeText", "시간: 00:00.0", 22, new Vector2(0f, -18f), new Vector2(332f, 36f), new Color(0.85f, 0.92f, 1f));
            timeTxt.alignment = TextAlignmentOptions.Left;
            timeTxt.fontStyle = FontStyles.Bold;

            // 2. Directly Below Top-Left Box: 4 Descender Part Slots
            string[] partShortNames = { "로프", "도르래", "벨트", "고리" };
            Image[] partImages = new Image[4];
            TextMeshProUGUI[] partLabels = new TextMeshProUGUI[4];

            GameObject partsBar = new GameObject("PartSlotsBar");
            partsBar.transform.SetParent(hudPanel.transform, false);
            Image partsBg = partsBar.AddComponent<Image>();
            partsBg.color = new Color(0.05f, 0.08f, 0.14f, 0.78f);
            RectTransform partsRt = partsBar.GetComponent<RectTransform>();
            partsRt.anchoredPosition = new Vector2(-440f, 224f);
            partsRt.sizeDelta = new Vector2(360f, 54f);

            for (int i = 0; i < 4; i++)
            {
                float slotX = -129f + i * 86f;
                GameObject slot = new GameObject($"PartSlot_{i}");
                slot.transform.SetParent(partsBar.transform, false);
                Image slotImg = slot.AddComponent<Image>();
                slotImg.color = new Color(0.28f, 0.30f, 0.34f, 0.85f);
                RectTransform sRt = slot.GetComponent<RectTransform>();
                sRt.anchoredPosition = new Vector2(slotX, 0f);
                sRt.sizeDelta = new Vector2(78f, 40f);
                partImages[i] = slotImg;

                TextMeshProUGUI lbl = CreateUiText(slot.transform, "Label", partShortNames[i], 17, Vector2.zero, new Vector2(74f, 36f), new Color(0.75f, 0.78f, 0.82f, 0.9f));
                lbl.fontStyle = FontStyles.Bold;
                partLabels[i] = lbl;
            }

            // 3. Top-Right Rearview Mirror Panel
            GameObject rearviewPanel = new GameObject("RearviewMirrorPanel");
            rearviewPanel.transform.SetParent(hudPanel.transform, false);
            Image rvFrame = rearviewPanel.AddComponent<Image>();
            rvFrame.color = new Color(0.06f, 0.08f, 0.12f, 0.90f);
            RectTransform rvRt = rearviewPanel.GetComponent<RectTransform>();
            rvRt.anchoredPosition = new Vector2(465f, 265f);
            rvRt.sizeDelta = new Vector2(268f, 162f);

            GameObject rvScreenObj = new GameObject("RearviewScreen");
            rvScreenObj.transform.SetParent(rearviewPanel.transform, false);
            RawImage rvRawImg = rvScreenObj.AddComponent<RawImage>();
            rvRawImg.uvRect = new Rect(1f, 0f, -1f, 1f); // Mirror horizontal flip
            RectTransform rvScreenRt = rvScreenObj.GetComponent<RectTransform>();
            rvScreenRt.anchoredPosition = new Vector2(0f, -8f);
            rvScreenRt.sizeDelta = new Vector2(252f, 134f);

            TextMeshProUGUI rvLabel = CreateUiText(rearviewPanel.transform, "RearviewLabel", "백미러 [M]", 14, new Vector2(0f, 68f), new Vector2(240f, 22f), new Color(0.75f, 0.88f, 1f));
            rvLabel.fontStyle = FontStyles.Bold;

            // 4. Center Objective Banner (Large at start, then fades out smoothly)
            GameObject objBanner = new GameObject("ObjectiveBanner");
            objBanner.transform.SetParent(hudPanel.transform, false);
            Image objBg = objBanner.AddComponent<Image>();
            objBg.color = new Color(0.05f, 0.08f, 0.14f, 0.86f);
            CanvasGroup objGroup = objBanner.AddComponent<CanvasGroup>();
            RectTransform objRt = objBanner.GetComponent<RectTransform>();
            objRt.anchoredPosition = new Vector2(0f, 125f);
            objRt.sizeDelta = new Vector2(780f, 118f);

            TextMeshProUGUI objBannerTxt = CreateUiText(objBanner.transform, "ObjectiveText",
                "목표: 빈 연구실 4곳에서 완강기 부품을 모으고\n교수님 연구실 벨튀 후 복도 끝 창문으로 탈출하세요!",
                26, Vector2.zero, new Vector2(740f, 96f), new Color(1f, 0.92f, 0.4f));
            objBannerTxt.fontStyle = FontStyles.Bold;
            objBanner.SetActive(false);

            // Urgent Warning / Grace Timer (hidden unless active)
            TextMeshProUGUI statusTxt = CreateUiText(hudPanel.transform, "StatusText", "", 22, new Vector2(0f, 295f), new Vector2(620f, 44f), new Color(1f, 0.85f, 0.25f));
            statusTxt.fontStyle = FontStyles.Bold;
            statusTxt.gameObject.SetActive(false);

            // High-contrast Interaction Prompt Backdrop
            GameObject promptBackdrop = new GameObject("PromptBackdrop");
            promptBackdrop.transform.SetParent(hudPanel.transform, false);
            Image promptBg = promptBackdrop.AddComponent<Image>();
            promptBg.color = new Color(0.05f, 0.08f, 0.14f, 0.84f);
            RectTransform promptRt = promptBackdrop.GetComponent<RectTransform>();
            promptRt.anchoredPosition = new Vector2(0f, -155f);
            promptRt.sizeDelta = new Vector2(880f, 58f);

            TextMeshProUGUI promptTxt = CreateUiText(promptBackdrop.transform, "PromptText", "", 23, Vector2.zero, new Vector2(850f, 52f), new Color(0.85f, 1f, 0.65f));
            promptTxt.fontStyle = FontStyles.Bold;
            promptBackdrop.SetActive(false);

            GameObject crosshairObj = new GameObject("Crosshair");
            crosshairObj.transform.SetParent(hudPanel.transform, false);
            Image chImg = crosshairObj.AddComponent<Image>();
            chImg.color = new Color(1f, 1f, 1f, 0.85f);
            crosshairObj.GetComponent<RectTransform>().sizeDelta = new Vector2(8f, 8f);

            // Hitmarker (X around crosshair)
            GameObject hitmarkerObj = new GameObject("Hitmarker", typeof(RectTransform));
            hitmarkerObj.transform.SetParent(hudPanel.transform, false);
            TextMeshProUGUI hmTxt = CreateUiText(hitmarkerObj.transform, "HM_Text", "×", 38, Vector2.zero, new Vector2(60f, 60f), new Color(1f, 0.3f, 0.25f));
            hmTxt.fontStyle = FontStyles.Bold;
            hitmarkerObj.SetActive(false);

            // Floating Score Popup above crosshair
            GameObject popupObj = new GameObject("ScorePopup", typeof(RectTransform));
            popupObj.transform.SetParent(hudPanel.transform, false);
            CanvasGroup popupGroup = popupObj.AddComponent<CanvasGroup>();
            RectTransform popupRt = popupObj.GetComponent<RectTransform>();
            popupRt.anchoredPosition = new Vector2(0f, 52f);
            popupRt.sizeDelta = new Vector2(420f, 50f);
            TextMeshProUGUI popupTxt = CreateUiText(popupObj.transform, "PopupText", "+250", 26, Vector2.zero, new Vector2(400f, 46f), new Color(1f, 0.90f, 0.25f));
            popupTxt.fontStyle = FontStyles.Bold;
            popupObj.SetActive(false);

            GameObject resultPanel = new GameObject("ResultPanel");
            resultPanel.transform.SetParent(canvasObj.transform, false);
            Image resBg = resultPanel.AddComponent<Image>();
            resBg.color = new Color(0.05f, 0.07f, 0.12f, 0.92f);
            RectTransform resRt = resultPanel.GetComponent<RectTransform>();
            resRt.sizeDelta = new Vector2(720f, 440f);

            TextMeshProUGUI resTitle = CreateUiText(resultPanel.transform, "ResultTitle", "결과", 42, new Vector2(0f, 145f), new Vector2(640f, 70f), Color.white);
            TextMeshProUGUI resDetail = CreateUiText(resultPanel.transform, "ResultDetail", "", 24, new Vector2(0f, 5f), new Vector2(640f, 190f), Color.white);

            GameObject restartBtnObj = new GameObject("RestartButton");
            restartBtnObj.transform.SetParent(resultPanel.transform, false);
            Image rImg = restartBtnObj.AddComponent<Image>();
            rImg.color = new Color(0.20f, 0.65f, 0.42f);
            Button restartBtn = restartBtnObj.AddComponent<Button>();
            RectTransform rRt = restartBtnObj.GetComponent<RectTransform>();
            rRt.anchoredPosition = new Vector2(0f, -145f);
            rRt.sizeDelta = new Vector2(260f, 64f);
            BoxCollider rCol = restartBtnObj.AddComponent<BoxCollider>();
            rCol.size = new Vector3(260f, 64f, 20f);
            CreateUiText(restartBtnObj.transform, "RestartLabel", "다시 하기 (R)", 26, Vector2.zero, new Vector2(240f, 56f), Color.white);

            HUDController hud = canvasObj.AddComponent<HUDController>();
            hud.SetReferences(canvas, hudPanel, scoreTxt, timeTxt, statusTxt, objGroup, objBannerTxt, promptTxt, promptBackdrop, crosshairObj, hitmarkerObj, popupTxt, popupGroup, sealGroup, partImages, partLabels, rearviewPanel, rvRawImg, rearviewCam, resultPanel, resTitle, resDetail, restartBtn);
            return hud;
        }

        private static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }

        private static Material GetRoomFloorMat(string type, Material labMat, Material officeMat, Material utilMat)
        {
            if (type == "lab") return labMat;
            if (type == "office") return officeMat;
            return utilMat;
        }

        private static Material GetRoomWallMat(string type, Material labMat, Material officeMat, Material utilMat)
        {
            if (type == "lab") return labMat;
            if (type == "office") return officeMat;
            return utilMat;
        }

        private static void BuildDescenderPart(Transform parent, string partName, Vector3 pos, Color glowColor)
        {
            GameObject root = new GameObject($"DescenderPart_{partName}");
            root.transform.SetParent(parent);
            root.transform.position = pos;

            Material pedestalMat = CreateSolidMat("PedestalMat", new Color(0.22f, 0.24f, 0.28f), 0.4f, 0.6f);
            Material partMat = CreateEmissiveMat($"PartGlow_{partName}", glowColor, 1.5f);

            GameObject ped = CreateLocalBox("Pedestal", root.transform, new Vector3(0f, 0.35f, 0f), new Vector3(0.55f, 0.7f, 0.55f), pedestalMat);
            UnityEngine.Object.DestroyImmediate(ped.GetComponent<Collider>());

            GameObject visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = new Vector3(0f, 1.05f, 0f);

            GameObject shape = CreatePart("PartShape", PrimitiveType.Cylinder, visual.transform, Vector3.zero, new Vector3(0.32f, 0.14f, 0.32f), partMat);
            shape.transform.localRotation = Quaternion.Euler(25f, 0f, 25f);
            CreatePart("PartCore", PrimitiveType.Cube, visual.transform, Vector3.zero, new Vector3(0.20f, 0.32f, 0.20f), partMat);

            Light glow = root.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = glowColor;
            glow.range = 4.5f;
            glow.intensity = 1.8f;

            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.0f, 0f);
            trigger.radius = 0.85f;

            DescenderPartPickup pickup = root.AddComponent<DescenderPartPickup>();
            pickup.Configure(partName, visual.transform);
        }

        private static void BuildTargetsAndObstacles(Transform parent, Material crateMat, Material redMat, Material metalMat)
        {
            GameObject fpsRoot = new GameObject("FPS_TargetsAndObstacles");
            fpsRoot.transform.SetParent(parent);

            Material whiteMat = CreateSolidMat("TargetWhiteMat", Color.white, 0f, 0.2f);
            Material orangeMat = CreateSolidMat("BarricadeOrangeMat", new Color(0.95f, 0.45f, 0.10f), 0.1f, 0.4f);

            // 8 Bonus Targets along corridors (+250 pts each)
            Vector3[] targetCoords =
            {
                new Vector3(22.0f * mapScale, 2.2f, 40.0f * mapScale),
                new Vector3(12.0f * mapScale, 2.2f, 28.6f * mapScale),
                new Vector3(26.0f * mapScale, 2.2f, 28.6f * mapScale),
                new Vector3(42.0f * mapScale, 2.2f, 28.6f * mapScale),
                new Vector3(58.0f * mapScale, 2.2f, 28.6f * mapScale),
                new Vector3(74.0f * mapScale, 2.2f, 28.6f * mapScale),
                new Vector3(88.0f * mapScale, 2.2f, 28.6f * mapScale),
                new Vector3(93.0f * mapScale, 2.2f, 16.5f * mapScale),
            };

            for (int i = 0; i < targetCoords.Length; i++)
            {
                GameObject tObj = new GameObject($"ShootTarget_{i}");
                tObj.transform.SetParent(fpsRoot.transform);
                tObj.transform.position = targetCoords[i];
                tObj.transform.rotation = (i == 0 || i == 7) ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 90f);

                // Bullseye disc + collider
                GameObject outer = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                outer.name = "Outer";
                outer.transform.SetParent(tObj.transform, false);
                outer.transform.localScale = new Vector3(0.75f, 0.04f, 0.75f);
                outer.GetComponent<Renderer>().sharedMaterial = redMat;

                CreatePart("MiddleRing", PrimitiveType.Cylinder, tObj.transform, new Vector3(0f, 0.005f, 0f), new Vector3(0.50f, 0.045f, 0.50f), whiteMat);
                CreatePart("Bullseye", PrimitiveType.Cylinder, tObj.transform, new Vector3(0f, 0.01f, 0f), new Vector3(0.24f, 0.05f, 0.24f), redMat);

                tObj.AddComponent<ShootableTarget>();
            }

            // 4 Destructible Hallway Obstacles (3 HP each, +150 pts)
            Vector3[] obstacleCoords =
            {
                new Vector3(46.0f * mapScale, 0f, 28.6f * mapScale),
                new Vector3(66.0f * mapScale, 0f, 28.6f * mapScale),
                new Vector3(82.0f * mapScale, 0f, 28.6f * mapScale),
                new Vector3(92.0f * mapScale, 0f, 22.0f * mapScale),
            };

            for (int i = 0; i < obstacleCoords.Length; i++)
            {
                GameObject obs = new GameObject($"DestructibleObstacle_{i}");
                obs.transform.SetParent(fpsRoot.transform);
                obs.transform.position = obstacleCoords[i];

                // Stacked crates + barricade
                GameObject baseCrate = CreateLocalBox("Crate_Main", obs.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.9f, 0.9f, 1.3f), crateMat);
                CreateLocalBox("Crate_Top", obs.transform, new Vector3(0.05f, 1.15f, -0.15f), new Vector3(0.65f, 0.5f, 0.75f), orangeMat);
                CreateLocalBox("Barricade_Stripe", obs.transform, new Vector3(0f, 0.75f, 0.66f), new Vector3(0.85f, 0.16f, 0.04f), metalMat);
                UnityEngine.Object.DestroyImmediate(baseCrate.GetComponent<Collider>());

                BoxCollider col = obs.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0.7f, 0f);
                col.size = new Vector3(1.0f, 1.4f, 1.4f);

                obs.AddComponent<DestructibleObstacle>();
            }
        }

        private static void BuildBulletinBoard(Transform parent, Vector3 pos, Material woodPanelMat, Material stainlessMat, Material redMat, Material metalMat)
        {
            GameObject board = new GameObject("Department_BulletinBoard");
            board.transform.SetParent(parent);
            board.transform.position = pos;

            Material woodWallMat = CreateTexturedMat("BulletinWoodWallMat", ProceduralTextureGenerator.GetOrCreateWoodDoorTexture(), new Color(0.88f, 0.72f, 0.56f), 0.05f, 0.30f, new Vector2(6f, 2f));
            Material corkMat = CreateSolidMat("CorkBoardMat", new Color(0.76f, 0.62f, 0.44f), 0f, 0.12f);
            Material paperWhiteMat = CreateSolidMat("PaperWhiteMat", new Color(0.97f, 0.97f, 0.95f), 0f, 0.1f);
            Material silhouetteMat = CreateSolidMat("PortraitSilhouetteMat", new Color(0.20f, 0.22f, 0.26f), 0f, 0.2f);
            Material goldPlaqueMat = CreateSolidMat("GoldPlaqueMat", new Color(0.76f, 0.60f, 0.26f), 0.7f, 0.55f);
            Material ledRedMat = CreateEmissiveMat("HydrantLedMat", new Color(1f, 0.15f, 0.12f), 2.5f);

            // Full-wall warm wood paneling (9.2m wide x 3.2m tall)
            CreateBox("WoodWall_Backing", board.transform, pos, new Vector3(0.05f, 3.25f, 9.3f), woodWallMat);

            // Top Header Text: 동국대학교 컴퓨터공학과 | School of Computer Engineering
            TextMeshPro headerTmp = CreateSignText(board.transform, "동국대학교   컴퓨터공학과   |   School of Computer Engineering",
                pos + new Vector3(0.045f, 1.18f, 0f), Quaternion.Euler(0f, -90f, 0f), 2.4f, new Color(0.92f, 0.93f, 0.95f));
            headerTmp.rectTransform.sizeDelta = new Vector2(8.8f, 0.8f);
            headerTmp.fontStyle = FontStyles.Bold;

            // Left & Right Recessed Corkboards (each 3.6m wide x 1.75m tall)
            CreateBox("Cork_Left", board.transform, pos + new Vector3(0.035f, -0.05f, -2.55f), new Vector3(0.03f, 1.75f, 3.65f), corkMat);
            CreateBox("Cork_Right", board.transform, pos + new Vector3(0.035f, -0.05f, 2.55f), new Vector3(0.03f, 1.75f, 3.65f), corkMat);

            // Left Board: 4x6 grid of portrait photo cards
            for (int row = 0; row < 4; row++)
            {
                for (int col = 0; col < 6; col++)
                {
                    if (row == 3 && col < 2) continue; // matches photo layout
                    float zOffset = -3.95f + col * 0.52f;
                    float yOffset = 0.52f - row * 0.38f;
                    CreateBox($"PhotoFrame_{row}_{col}", board.transform, pos + new Vector3(0.055f, yOffset, zOffset), new Vector3(0.015f, 0.27f, 0.22f), paperWhiteMat);
                    CreateBox($"PhotoSil_{row}_{col}", board.transform, pos + new Vector3(0.064f, yOffset, zOffset), new Vector3(0.008f, 0.17f, 0.14f), silhouetteMat);
                }
            }

            // Center Pillar: Gold Plaque + Stainless Steel Fire Hydrant Cabinet + Red Extinguisher
            CreateBox("Center_Plaque", board.transform, pos + new Vector3(0.045f, 0.58f, 0f), new Vector3(0.03f, 0.34f, 0.68f), goldPlaqueMat);

            // Stainless Steel Fire Hydrant Cabinet (옥내소화전)
            CreateBox("Hydrant_Cabinet", board.transform, pos + new Vector3(0.07f, -0.35f, 0f), new Vector3(0.12f, 1.32f, 0.86f), stainlessMat);
            CreatePart("Hydrant_Bell", PrimitiveType.Cylinder, board.transform, new Vector3(0.135f, 0.16f, -0.14f), new Vector3(0.14f, 0.03f, 0.14f), redMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            CreatePart("Hydrant_LED", PrimitiveType.Sphere, board.transform, new Vector3(0.135f, 0.16f, 0.14f), new Vector3(0.05f, 0.05f, 0.05f), ledRedMat);
            CreateBox("Hydrant_Handle", board.transform, pos + new Vector3(0.135f, -0.45f, -0.28f), new Vector3(0.02f, 0.14f, 0.04f), metalMat);

            // Red Fire Extinguisher on the floor at bottom-left of cabinet
            CreatePart("Extinguisher_Body", PrimitiveType.Cylinder, board.transform, new Vector3(0.16f, -1.38f, -0.62f), new Vector3(0.18f, 0.28f, 0.18f), redMat);
            CreatePart("Extinguisher_Nozzle", PrimitiveType.Cube, board.transform, new Vector3(0.16f, -1.08f, -0.62f), new Vector3(0.05f, 0.10f, 0.12f), silhouetteMat);

            // Right Board: Pinned Notice Sheets
            CreateBox("Notice_A", board.transform, pos + new Vector3(0.055f, 0.05f, 2.15f), new Vector3(0.015f, 0.52f, 0.40f), paperWhiteMat);
            CreateSignText(board.transform, "[학사 공지]\n연구실 정숙 유지", pos + new Vector3(0.068f, 0.05f, 2.15f), Quaternion.Euler(0f, -90f, 0f), 0.7f, Color.black);

            CreateBox("Notice_B", board.transform, pos + new Vector3(0.055f, 0.05f, 2.62f), new Vector3(0.015f, 0.52f, 0.40f), paperWhiteMat);
            CreateSignText(board.transform, "[비상 대피]\n빈 연구실 4곳\n완강기 부품 수집", pos + new Vector3(0.068f, 0.05f, 2.62f), Quaternion.Euler(0f, -90f, 0f), 0.7f, Color.black);

            CreateBox("Notice_C", board.transform, pos + new Vector3(0.055f, 0.05f, 3.85f), new Vector3(0.015f, 0.56f, 0.38f), paperWhiteMat);
            CreateSignText(board.transform, "[연구실]\nK · O · D · P", pos + new Vector3(0.068f, 0.05f, 3.85f), Quaternion.Euler(0f, -90f, 0f), 0.7f, Color.black);
        }

        private static void CreateMountedSign(Transform parent, string label, Vector3 pos, Quaternion rot, Material plateMat)
        {
            GameObject signRoot = new GameObject($"SignRoot_{label.Replace("\n", "_")}");
            signRoot.transform.SetParent(parent);
            signRoot.transform.position = pos;
            signRoot.transform.rotation = rot;

            GameObject plate = CreateBox("Plate", signRoot.transform, pos, new Vector3(1.55f, 0.38f, 0.03f), plateMat);
            plate.transform.localRotation = Quaternion.identity;
            UnityEngine.Object.DestroyImmediate(plate.GetComponent<Collider>());

            TextMeshPro tmp = CreateSignText(signRoot.transform, label, pos, rot, 1.45f, Color.white);
            tmp.transform.localPosition = new Vector3(0f, 0f, -0.025f);
            tmp.transform.localRotation = Quaternion.identity;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject CreateLocalBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject CreatePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static TextMeshPro CreateSignText(Transform parent, string text, Vector3 pos, Quaternion rot, float fontSize, Color color)
        {
            GameObject go = new GameObject($"Sign_{text.Replace("\n", "_")}");
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.rotation = rot;
            TextMeshPro tmp = go.AddComponent<TextMeshPro>();
            if (_koreanTmpFont != null) tmp.font = _koreanTmpFont;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.rectTransform.sizeDelta = new Vector2(3.5f, 1.2f);
            return tmp;
        }

        private static TextMeshProUGUI CreateUiText(
            Transform parent, string name, string content, float fontSize, Vector2 anchoredPos, Vector2 size, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (_koreanTmpFont != null) tmp.font = _koreanTmpFont;
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return tmp;
        }

        private static Material CreateTexturedMat(string name, Texture2D tex, Color tint, float metallic, float smoothness, Vector2 tiling)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = tint;
            if (tex != null)
            {
                mat.mainTexture = tex;
                mat.mainTextureScale = tiling;
            }
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateSolidMat(string name, Color color, float metallic, float smoothness)
        {
            return CreateTexturedMat(name, null, color, metallic, smoothness, Vector2.one);
        }

        private static Material CreateGlassMat(string name, Color color)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = color;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.9f);
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateEmissiveMat(string name, Color color, float intensity)
        {
            Material mat = CreateSolidMat(name, color, 0f, 0.2f);
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * intensity);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static TMP_FontAsset GetOrCreateKoreanTmpFont()
        {
            TMP_FontAsset tmpFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(KoreanTmpAssetPath);
            if (tmpFont == null || tmpFont.material == null || tmpFont.material.shader == null || tmpFont.material.shader.name.Contains("Error"))
            {
                if (tmpFont != null) AssetDatabase.DeleteAsset(KoreanTmpAssetPath);

                AssetDatabase.ImportAsset(KoreanFontPath, ImportAssetOptions.ForceSynchronousImport);
                Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(KoreanFontPath);
                if (sourceFont == null)
                {
                    Debug.LogWarning("[DepartmentSceneBuilder] Korean source font not found at " + KoreanFontPath);
                    return null;
                }

                tmpFont = TMP_FontAsset.CreateFontAsset(sourceFont);
                tmpFont.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                AssetDatabase.CreateAsset(tmpFont, KoreanTmpAssetPath);
                if (tmpFont.atlasTexture != null)
                {
                    tmpFont.atlasTexture.name = "KoreanTMP Atlas";
                    AssetDatabase.AddObjectToAsset(tmpFont.atlasTexture, tmpFont);
                }
                if (tmpFont.material != null)
                {
                    tmpFont.material.name = "KoreanTMP Material";
                    AssetDatabase.AddObjectToAsset(tmpFont.material, tmpFont);
                }
                AssetDatabase.SaveAssets();
            }

            // Register as fallback in TMP Settings so LiberationSans SDF never shows □□□ for Korean
            TMP_Settings settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset");
            if (settings != null)
            {
                if (TMP_Settings.fallbackFontAssets == null)
                {
                    // Use SerializedObject to safely add fallback
                }
                SerializedObject so = new SerializedObject(settings);
                SerializedProperty fallbackProp = so.FindProperty("m_fallbackFontAssets");
                if (fallbackProp != null)
                {
                    bool alreadyAdded = false;
                    for (int i = 0; i < fallbackProp.arraySize; i++)
                    {
                        if (fallbackProp.GetArrayElementAtIndex(i).objectReferenceValue == tmpFont)
                        {
                            alreadyAdded = true;
                            break;
                        }
                    }
                    if (!alreadyAdded)
                    {
                        fallbackProp.InsertArrayElementAtIndex(fallbackProp.arraySize);
                        fallbackProp.GetArrayElementAtIndex(fallbackProp.arraySize - 1).objectReferenceValue = tmpFont;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(settings);
                        AssetDatabase.SaveAssets();
                    }
                }
            }

            return tmpFont;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath).Replace("\\", "/");
            string folder = Path.GetFileName(assetPath);
            AssetDatabase.CreateFolder(parent, folder);
        }
    }
}
