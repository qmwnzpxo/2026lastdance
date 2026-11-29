using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnMachine.EditorTools
{
    /// <summary>
    /// 마감 정리 (2026-11-30 현민 승인): Chapter_1_Boss 에 v2 연결·그로기 바를 적용하고 **저장**,
    /// 보스 Animator 에 Int 'State' 파라미터 추가 (레거시 SetInteger("State") 경고 제거). 결과는 로그 [BatchApply].
    /// 실행: Unity.exe -batchmode -projectPath . -executeMethod UnMachine.EditorTools.BossBatchApply.ApplyChapter1 -logFile x.log
    /// </summary>
    public static class BossBatchApply
    {
        private const string ScenePath = "Assets/Scenes_Main/Chapter_1_Boss.unity";
        private const string ControllerPath = "Assets/Sprites/Animation_Sprites/Enemys/New_Boss/Boss.controller";
        private const string StateParameter = "State";

        /// <summary>batchmode 진입점.</summary>
        public static void ApplyChapter1()
        {
            var report = new StringBuilder("[BatchApply] 마감 정리\n");
            int fails = 0;
            try
            {
                fails += AddStateParameter(report);
                fails += ApplyAndSaveScene(report);
            }
            catch (Exception e)
            {
                fails++;
                report.AppendLine($"  ✗ 예외: {e}");
            }
            finally
            {
                report.AppendLine($"[BatchApply] 결과: 실패 {fails}");
                Debug.Log(report.ToString());
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(fails == 0 ? 0 : 1);
                }
            }
        }

        private static int AddStateParameter(StringBuilder report)
        {
            // ★ [현민(LHM) 작업 · 외부 스크립트] 공용 애니메이터 Sprites/.../New_Boss/Boss.controller 에 Int 'State' 파라미터 추가 (2026-11-30 현민 승인, 상태·전이 변경 없음)
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                report.AppendLine($"  ✗ Animator 컨트롤러 없음: {ControllerPath}");
                return 1;
            }

            foreach (AnimatorControllerParameter parameter in controller.parameters)
            {
                if (parameter.name == StateParameter)
                {
                    report.AppendLine($"  = Animator '{StateParameter}' 이미 있음 ({parameter.type})");
                    return 0;
                }
            }

            controller.AddParameter(StateParameter, AnimatorControllerParameterType.Int);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            report.AppendLine($"  ✓ Animator '{StateParameter}' (Int) 추가 — 상태·전이는 그대로");
            return 0;
        }

        private static int ApplyAndSaveScene(StringBuilder report)
        {
            // ★ [현민(LHM) 작업 · 외부 스크립트] 공용 씬 Scenes_Main/Chapter_1_Boss.unity 를 열어 v2 연결·그로기 바 적용 후 저장 (2026-11-30 현민 승인). Main Camera 의 URP PixelPerfectCamera 가 바꾼 Viewport Rect 는 원래 값으로 복원
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // URP PixelPerfectCamera 가 batchmode 창 비율로 카메라 Viewport Rect 를 다시 계산해 저장되는 것을 막는다:
            // 연 직후 값을 기억했다가 저장 직전에 되돌린다 (런타임엔 실제 화면 기준으로 다시 계산됨).
            Camera[] cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var originalRects = new Rect[cameras.Length];
            for (int i = 0; i < cameras.Length; i++)
            {
                originalRects[i] = Sanitize(ReadViewportRect(cameras[i]));
            }

            BossController[] bosses =
                Object.FindObjectsByType<BossController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (bosses.Length != 1)
            {
                report.AppendLine($"  ✗ BossController {bosses.Length}개");
                return 1;
            }

            Selection.activeGameObject = bosses[0].gameObject;
            MethodInfo setup = typeof(BossSceneSetupTool).GetMethod("Setup", BindingFlags.NonPublic | BindingFlags.Static);
            if (setup == null)
            {
                report.AppendLine("  ✗ BossSceneSetupTool.Setup 없음");
                return 1;
            }

            setup.Invoke(null, null); // 연결 + 그로기 바 (이미 있으면 건너뜀)

            for (int i = 0; i < cameras.Length; i++)
            {
                Rect now = ReadViewportRect(cameras[i]);
                if (now != originalRects[i])
                {
                    WriteViewportRect(cameras[i], originalRects[i]);
                    report.AppendLine($"  · {cameras[i].name} Viewport Rect 복원 ({now} → {originalRects[i]})");
                }
            }

            if (!EditorSceneManager.SaveScene(scene))
            {
                report.AppendLine($"  ✗ 씬 저장 실패: {ScenePath}");
                return 1;
            }

            report.AppendLine($"  ✓ {ScenePath} v2 연결·그로기 바 적용 후 저장");
            return 0;
        }

        /// <summary>0~1 범위를 벗어난 Viewport Rect(PixelPerfectCamera 가 남긴 값)는 기본값 (0,0,1,1) 로.</summary>
        private static Rect Sanitize(Rect rect)
        {
            const float Epsilon = 0.0001f;
            bool isInside = rect.x >= -Epsilon && rect.y >= -Epsilon
                            && rect.xMax <= 1f + Epsilon && rect.yMax <= 1f + Epsilon;
            return isInside ? rect : new Rect(0f, 0f, 1f, 1f);
        }

        private static Rect ReadViewportRect(Camera camera)
        {
            SerializedProperty prop = new SerializedObject(camera).FindProperty("m_NormalizedViewPortRect");
            return prop != null ? prop.rectValue : camera.rect;
        }

        private static void WriteViewportRect(Camera camera, Rect rect)
        {
            var so = new SerializedObject(camera);
            SerializedProperty prop = so.FindProperty("m_NormalizedViewPortRect");
            if (prop == null)
            {
                return;
            }

            prop.rectValue = rect;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
