using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnMachine.Boss;
using Object = UnityEngine.Object;

namespace UnMachine.EditorTools
{
    /// <summary>
    /// batchmode 검사: Chapter_1_Boss 를 메모리에서 열고 '열린 씬 보스에 v2 연결'(그로기 바 포함)을 실행한 뒤
    /// 결과를 검사하고 **저장하지 않고** 종료한다. 결과는 로그의 [BatchCheck] 줄.
    /// 실행: Unity.exe -batchmode -projectPath . -executeMethod UnMachine.EditorTools.BossBatchCheck.RunChapter1Setup -logFile x.log
    /// </summary>
    public static class BossBatchCheck
    {
        private const string ScenePath = "Assets/Scenes_Main/Chapter_1_Boss.unity";
        private const string GroggyMaterialPath = "Assets/LHM/1_Material/Boss Groggy.mat";

        private static StringBuilder _report;
        private static int _fails;

        /// <summary>batchmode 진입점.</summary>
        public static void RunChapter1Setup()
        {
            _report = new StringBuilder("[BatchCheck] Chapter_1_Boss v2 연결 검사 (저장 안 함)\n");
            _fails = 0;
            try
            {
                Run();
            }
            catch (Exception e)
            {
                Fail($"예외: {e}");
            }
            finally
            {
                _report.AppendLine($"[BatchCheck] 결과: 실패 {_fails}");
                Debug.Log(_report.ToString());
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(_fails == 0 ? 0 : 1);
                }
            }
        }

        private static void Run()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BossController[] bosses =
                Object.FindObjectsByType<BossController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Expect(bosses.Length == 1, $"BossController 1개 (실제 {bosses.Length})");
            if (bosses.Length != 1)
            {
                return;
            }

            BossController boss = bosses[0];
            Selection.activeGameObject = boss.gameObject;

            // 원본 체력바 상태 (툴 실행 전)
            // ★ [현민(LHM) 작업 · 외부 스크립트] SYS/BossHealthBarBridge·UnifiedHealthBarVisual 를 검사용으로 읽기만 함
            BossHealthBarBridge[] bridgesBefore =
                Object.FindObjectsByType<BossHealthBarBridge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Expect(bridgesBefore.Length >= 1, $"SYS 체력바 브릿지 존재 ({bridgesBefore.Length})");
            UnifiedHealthBarVisual hpVisual = bridgesBefore.Length > 0
                ? bridgesBefore[0].GetComponent<UnifiedHealthBarVisual>()
                : null;
            Material hpMaterialBefore = hpVisual != null ? GetRef<Material>(hpVisual, "sourceMaterial") : null;

            // 툴 실행 (메뉴와 같은 경로)
            MethodInfo setup = typeof(BossSceneSetupTool).GetMethod("Setup", BindingFlags.NonPublic | BindingFlags.Static);
            Expect(setup != null, "BossSceneSetupTool.Setup 찾음");
            if (setup == null)
            {
                return;
            }

            setup.Invoke(null, null);

            // ── 보스 컴포넌트·참조 ──
            Expect(boss.TryGetComponent(out BossFlowDriver driver), "BossFlowDriver 추가됨");
            Expect(boss.TryGetComponent(out BossTelegraphView telegraph), "BossTelegraphView 추가됨");
            Expect(boss.TryGetComponent(out ComboSignalView combo), "ComboSignalView 추가됨");
            Expect(boss.TryGetComponent(out BossGroggyDriver groggy), "BossGroggyDriver 추가됨");
            if (driver == null || groggy == null)
            {
                return;
            }

            Expect(GetBool(boss, "_useFlowV2"), "BossController.Use Flow V2 = On");
            Expect(GetRef<Object>(boss, "_flowDriver") == driver, "BossController.Flow Driver = Driver");
            Expect(GetRef<Object>(driver, "_config") != null, "Driver.Config");
            Expect(GetRef<Object>(driver, "_boss") == boss, "Driver.Boss");
            Expect(GetRef<Object>(driver, "_attackPatterns") != null, "Driver.Attack Patterns");
            Expect(GetRef<Object>(driver, "_patternTable") != null, "Driver.Pattern Table");

            var jumpSlam = GetRef<JumpSlamConfig>(driver, "_jumpSlam");
            Expect(jumpSlam != null, $"Driver.Jump Slam = {(jumpSlam != null ? jumpSlam.name : "없음")}");
            if (jumpSlam != null)
            {
                Info($"  JumpSlam 방 x {jumpSlam.RoomMinX:F2} ~ {jumpSlam.RoomMaxX:F2}, 바닥 y {jumpSlam.GroundY:F2}, " +
                     $"공중 y {jumpSlam.AirY:F2} / 보스 위치 {boss.transform.position}");
                Expect(jumpSlam.RoomMinX < boss.transform.position.x && boss.transform.position.x < jumpSlam.RoomMaxX,
                    "보스 x 가 방 x 범위 안");
                Expect(jumpSlam.GroundY <= boss.transform.position.y + 0.01f, "바닥 y ≤ 보스 y");
            }

            Expect(telegraph != null && GetRef<Object>(telegraph, "_driver") == driver, "TelegraphView.Driver");
            Expect(combo != null && GetRef<Object>(combo, "_driver") == driver, "ComboSignalView.Driver");
            Expect(GetRef<Object>(groggy, "_config") != null, "GroggyDriver.Config");
            Expect(GetRef<Object>(groggy, "_flowDriver") == driver, "GroggyDriver.Flow Driver");
            Expect(GetRef<Object>(groggy, "_attackPatterns") != null, "GroggyDriver.Attack Patterns");

            GameClockDriver[] clocks =
                Object.FindObjectsByType<GameClockDriver>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Expect(clocks.Length == 1, $"GameClockDriver 1개 ({clocks.Length})");

            // ── 그로기 바 ──
            BossGroggyBar[] bars =
                Object.FindObjectsByType<BossGroggyBar>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Expect(bars.Length == 1, $"BossGroggyBar 1개 ({bars.Length})");
            if (bars.Length != 1)
            {
                return;
            }

            BossGroggyBar bar = bars[0];
            var root = GetRef<GameObject>(bar, "_root");
            var visual = GetRef<UnifiedHealthBarVisual>(bar, "_visual");
            Expect(GetRef<Object>(bar, "_groggy") == groggy, "GroggyBar.Groggy");
            Expect(GetRef<Object>(bar, "_boss") == boss, "GroggyBar.Boss");
            Expect(root != null && root != bar.gameObject, "GroggyBar.Root = 자식 (자기 자신 아님)");
            Expect(visual != null, "GroggyBar.Visual = SYS 체력바 복제 (UnifiedHealthBarVisual)");
            Info($"  그로기 바 경로: {GetPath(bar.transform)}");

            if (visual != null)
            {
                Expect(visual.GetComponent<BossHealthBarBridge>() == null, "복제본에 HP 브릿지 없음");
                Expect(visual != hpVisual, "복제본 ≠ 원본 체력바");
                var groggyMaterial = AssetDatabase.LoadAssetAtPath<Material>(GroggyMaterialPath);
                Expect(GetRef<Material>(visual, "sourceMaterial") == groggyMaterial, "복제본 머티리얼 = Boss Groggy.mat");
                Expect(GetRef<Object>(visual, "rootCanvas") != null, "복제본 rootCanvas 연결");
                if (groggyMaterial != null && groggyMaterial.HasProperty("_ColorFill"))
                {
                    Info($"  Boss Groggy _ColorFill = {groggyMaterial.GetColor("_ColorFill")}");
                }
            }

            if (hpVisual != null)
            {
                Expect(hpVisual.GetComponent<BossHealthBarBridge>() != null, "원본 체력바 브릿지 그대로");
                Expect(GetRef<Material>(hpVisual, "sourceMaterial") == hpMaterialBefore, "원본 체력바 머티리얼 그대로");

                // 위치: 그로기 바가 체력바보다 아래, 같은 부모
                var hpRect = (RectTransform)hpVisual.transform;
                var barRect = (RectTransform)bar.transform;
                Expect(barRect.parent == hpRect.parent, $"그로기 바 부모 = 체력바 부모 ({hpRect.parent.name})");
                Vector3[] hpCorners = new Vector3[4];
                Vector3[] barCorners = new Vector3[4];
                hpRect.GetWorldCorners(hpCorners);
                barRect.GetWorldCorners(barCorners);
                Info($"  체력바 월드 y {hpCorners[0].y:F1}~{hpCorners[1].y:F1}, 그로기 바 y {barCorners[0].y:F1}~{barCorners[1].y:F1}, " +
                     $"폭 {hpCorners[2].x - hpCorners[0].x:F0} / {barCorners[2].x - barCorners[0].x:F0}");
                Expect(barCorners[1].y <= hpCorners[0].y + 0.01f, "그로기 바가 체력바 아래");
            }

            // ── 툴 재실행 시 중복 생성 없음 ──
            setup.Invoke(null, null);
            BossGroggyBar[] barsAfter =
                Object.FindObjectsByType<BossGroggyBar>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Expect(barsAfter.Length == 1, $"재실행 후에도 그로기 바 1개 ({barsAfter.Length})");
            Expect(boss.GetComponents<BossFlowDriver>().Length == 1, "재실행 후에도 Driver 1개");
        }

        private static T GetRef<T>(Object target, string field) where T : Object
        {
            SerializedProperty prop = new SerializedObject(target).FindProperty(field);
            return prop != null ? prop.objectReferenceValue as T : null;
        }

        private static bool GetBool(Object target, string field)
        {
            SerializedProperty prop = new SerializedObject(target).FindProperty(field);
            return prop != null && prop.propertyType == SerializedPropertyType.Boolean && prop.boolValue;
        }

        private static void Expect(bool condition, string label)
        {
            if (condition)
            {
                _report.AppendLine($"  ✓ {label}");
            }
            else
            {
                Fail(label);
            }
        }

        private static void Fail(string label)
        {
            _fails++;
            _report.AppendLine($"  ✗ {label}");
        }

        private static void Info(string text)
        {
            _report.AppendLine(text);
        }

        private static string GetPath(Transform target)
        {
            string path = target.name;
            for (Transform t = target.parent; t != null; t = t.parent)
            {
                path = t.name + "/" + path;
            }

            return path;
        }
    }
}
