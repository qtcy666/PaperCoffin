using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 一次性自检：编辑器 / 发布版表现一致性 + 本轮 7 项界面与对峙修正。
    /// 纯文本 / 序列化字段断言，不加载场景、不依赖 PlayMode，可在批处理里直接跑。
    /// 用法：Unity -batchmode -executeMethod PaperCoffin.Editor.ParityAndLayoutAudit.Run
    /// </summary>
    public static class ParityAndLayoutAudit
    {
        private const string Root = "Assets/_Project";

        private static string Read(string relative)
        {
            var path = Path.Combine(Application.dataPath, relative);
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }

        private static string Src(string name)
        {
            var dir = Path.Combine(Application.dataPath, "_Project/Scripts");
            var files = Directory.GetFiles(dir, name, SearchOption.AllDirectories);
            return files.Length > 0 ? File.ReadAllText(files[0]) : "";
        }

        private static void Need(bool ok, string label)
        {
            if (!ok) throw new Exception("PARITY_AUDIT=FAIL " + label);
        }

        private static string Block(string yaml, string id)
        {
            var m = Regex.Match(yaml, @"^--- !u!\d+ &" + id + @"\s*$(.*?)(?=^--- !u!|\Z)",
                RegexOptions.Singleline | RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string Field(string block, string key)
        {
            var m = Regex.Match(block, @"^\s*" + Regex.Escape(key) + @":[ \t]*(.*)$", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        [MenuItem("Paper Coffin/Audit/编辑器与发布版一致性自检")]
        public static void Run()
        {
            var mansion = Read("_Project/Scenes/Mansion.unity");
            var calib = Read("_Project/Scenes/Calibration.unity");
            Need(mansion.Length > 10000 && calib.Length > 1000, "场景文件可读");

            // ① 发布版首发场景 = Calibration（这是所有 UI 自举差异的来源）
            var scenes = EditorBuildSettings.scenes;
            Need(scenes.Length > 0 && scenes[0].path.EndsWith("Calibration.unity"), "构建场景 0 = Calibration");

            // ② 场景 UI 重绑定器与 5 个实现者
            var rebinder = Src("SceneUiRebinder.cs");
            Need(rebinder.Contains("RuntimeInitializeLoadType.BeforeSceneLoad")
                 && rebinder.Contains("SceneManager.sceneLoaded += OnSceneLoaded")
                 && rebinder.Contains("SCENE_UI_REBIND=OK")
                 && rebinder.Contains("ISceneEventReattachable")
                 && rebinder.Contains("RegisterEvents"), "SceneUiRebinder 自举/订阅/日志/事件重挂");
            string[] rebindables = { "StoryNarrator.cs", "GameplayPolish.cs", "SkullAshSequence.cs",
                "Ghost3DConfrontationDirector.cs", "FearJumpscareDirector.cs" };
            var bound = 0;
            foreach (var f in rebindables)
            {
                var s = Src(f);
                Need(s.Contains("ISceneUiRebindable") && s.Contains("SceneUiRebinder.Register(this)")
                     && s.Contains("RebindToScene()"), f + " 已接入重绑定");
                bound++;
            }

            string[] reattachers = { "HorrorSfxDirector.cs", "FearJumpscareDirector.cs", "GameplayPolish.cs" };
            var reattached = 0;
            foreach (var f in reattachers)
            {
                var s = Src(f);
                Need(s.Contains("ISceneEventReattachable")
                     && s.Contains("SceneUiRebinder.RegisterEvents(this)")
                     && s.Contains("ReattachSceneEvents()"), f + " 已接入事件重挂");
                reattached++;
            }

            // ③ 校准：灰框关闭、字号统一、阶段大字移到环上方、诊断原因可读
            var altar = Block(calib, "667837328");
            Need(Field(altar, "m_Enabled") == "0", "灰色祭坛矩形已关闭");
            var status = Block(calib, "202036945");
            Need(Field(status, "m_fontSize") == "24", "状态文本字号统一为 24");
            var overlay = Src("CalibrationOverlay.cs");
            Need(overlay.Contains("altarImage.enabled = false") && overlay.Contains("DiagnoseSignal")
                 && overlay.Contains("mode_not_allowed") && overlay.Contains("new Vector2(0.05f, 0.700f"),
                "校准屏去灰框/原因诊断/阶段不挡中央");

            // ④ 主菜单双栏 + 模式面板按钮回到框内
            var title = Block(mansion, "188261097");
            var newGame = Block(mansion, "320057473");
            Need(Field(title, "m_AnchoredPosition").Contains("x: -420"), "主菜单标题移到左栏");
            Need(Field(newGame, "m_AnchoredPosition").Contains("x: 440"), "主菜单按钮移到右栏");
            var mouse = Block(mansion, "1553632307");
            var assist = Block(mansion, "741142282");
            Need(Field(mouse, "m_AnchoredPosition").Contains("y: 128")
                 && Field(assist, "m_AnchoredPosition").Contains("y: 36"), "两枚模式按钮落在灰框内");
            Need(Src("ModeSelectPanel.cs").Contains("ApplyBalancedLayout"), "模式面板运行时兜底布局");

            // ⑤ 对峙打光只作用于模型层
            var director = Src("Ghost3DConfrontationDirector.cs");
            var spiritMask = Regex.Matches(director, @"cullingMask = 1 << SpiritLitLayer").Count;
            Need(spiritMask == 4, "四点布光均只照纸灵层（实际 " + spiritMask + "）");
            Need(director.Contains("private const int SpiritLitLayer = 29")
                 && director.Contains("ConfrontCameraMask") && director.Contains("MakeUnlitMat")
                 && director.Contains("FindUnlitShader"), "纸灵专用层 / 环境不受光材质");
            Need(director.Contains("UpdateDistractionHint"), "走神可视警告");

            var polish = Src("GameplayPolish.cs");
            Need(polish.Contains("PauseMenu") && polish.Contains("KeyCode.Escape")
                 && polish.Contains("TogglePause"), "ESC 暂停菜单在编辑器与发布版都生效");

            // ⑥ 恐惧视觉：高恐惧压低烛光
            var ambient = Src("AmbientController.cs");
            Need(ambient.Contains("candleFearSuppression") && ambient.Contains("cc.a =")
                 && ambient.Contains("0.92f, 0.02f, 0.02f"),
                "高恐惧时烛光染成血红（不是发黄）且保留 alpha 契约");

            // ⑥b 2026-12-13 演示快捷键与反馈修正（编辑器 / 发布版共用同一份源码）
            var shortcuts = Src("DemoShortcuts.cs");
            Need(shortcuts.Contains("KeyCode.F7") && shortcuts.Contains("BeginStandoff")
                 && shortcuts.Contains("KeyCode.F6"),
                "F6/F7 演示快捷键走既有入口且无提示横幅");
            Need(Src("FearJumpscareDirector.cs").Contains("DemoForceChance100"),
                "高恐惧翻物 100% 跳脸演示开关");
            Need(Src("EcgGraph.cs").Contains("CanvasRenderer") && Src("EcgGraph.cs").Contains("AddBackdrop"),
                "右下角心电图可见（CanvasRenderer + 底衬）");
            Need(Src("GhostDirector.cs").Contains("FearRoarAndTwoSteps")
                 && Src("GhostDirector.cs").Contains("encounterCooldown = 15f"),
                "高恐惧两次逼近 + 15s 遭遇冷却");
            Need(Src("AdaptiveAudioMath.cs").Contains("0.42f + 0.52f * over")
                 && Src("AdaptiveAudioMath.cs").Contains("0.13f * Mathf.Clamp01(intensity)"),
                "心跳/耳语更响、BGM 音调更低但音量倍率不变");

            // ⑥c 紧张门槛放宽到 1s + 短时数据中断容忍（编辑器 / 发布版共用源码）
            Need(Src("FearBaselineProfile.cs").Contains("SustainSeconds = 1.0f")
                 && Src("FearBaselineProfile.cs").Contains("GapGraceSeconds = 1.5f"),
                "紧张门槛 1s + 数据中断宽限 1.5s");
            Need(Src("FearTensionGate.cs").Contains("gapSeconds <= FearBaselineProfile.GapGraceSeconds")
                 && Src("FearTensionGate.cs").Contains("冻结计时"),
                "数据中断期冻结紧张计时、不清零");

            // ⑥c2 实际采用阈值回让：测量值 −0.05，低于测量值但不破服务阈值
            Need(Src("FearBaselineProfile.cs").Contains("OnsetDiscount = 0.05f")
                 && Src("FearBaselineProfile.cs").Contains("MeasuredOnset - OnsetDiscount"),
                "实际阈值 = 测量值 − 0.05 回让，更容易触发紧张");
            Need(mansion.Contains("encounterCooldown: 15"),
                "场景遭遇冷却与代码 15f 一致（发布版读场景值）");

            // ⑥c3 高恐惧时积温快速下降 + 吼叫间隔翻倍
            Need(Src("ComposureManager.cs").Contains("highFearDrainPerSecond = 2.0f")
                 && Src("ComposureManager.cs").Contains("CurrentStress01() >= highFearOnset"),
                "高恐惧（压力≥0.75）按 2.0/s 快速扣温，优先于聚气");
            Need(Src("GhostDirector.cs").Contains("fearApproachInterval = 16f")
                 && mansion.Contains("fearApproachInterval: 16"),
                "高恐惧吼叫/逼近间隔翻倍 8s→16s（代码与场景一致）");

            // ⑥d 积温数字改为 ui_heart_flame 心火图（上端按积温裁切）
            var vitalsSrc = Src("VitalsHud.cs");
            Need(vitalsSrc.Contains("warmFlameSprite") && vitalsSrc.Contains("Image.Type.Filled")
                 && vitalsSrc.Contains("Image.FillMethod.Vertical") && vitalsSrc.Contains("Image.OriginVertical.Bottom")
                 && vitalsSrc.Contains("state.warmth / GameState.WarmthMax"),
                "积温改为心火图：Filled/Vertical/Bottom + warmth/WarmthMax");
            Need(mansion.Contains("warmFlameSprite: {fileID: 21300000, guid: ba69a220ddb3c254e8ab53c0fb6c5661"),
                "场景里 VitalsHud 引用了 ui_heart_flame 素材");

            // ⑦ 失败特效 + 文字提示 + 首次对峙骷髅头
            var ghost = Src("GhostDirector.cs");
            Need(ghost.Contains("GameEvents.RaiseDamageFlash()")
                 && ghost.Contains("HorrorSfxDirector.PlayGhostShriek()")
                 && ghost.Contains("对峙失败 · 你把视线移开了"), "对峙失败特效与文字提示");
            var phone = Src("PhoneEventController.cs");
            Need(phone.Contains("SKULL_REVEAL=OK") && phone.Contains("Stage = PhoneStage.SkullRevealed"),
                "首次对峙胜/败都出现骷髅头");
            Need(Src("SkullAshSequence.cs").Contains("nextRebind"), "骷髅头层引用兜底");

            // ⑧ 发布版回放显式开关（校准失败诊断）
            var receiver = Read("../Packages/com.papercoffin.fear-system/Runtime/EEG/AthenaReceiver.cs");
            Need(receiver.Contains("ExplicitReplayOptIn") && receiver.Contains("LastRejectReason")
                 && receiver.Contains("RELEASE_REPLAY=ON"), "发布版 replay 显式开关与拒绝原因");

            // ⑨ 手形光标：正式构建贴图必须 CPU 可读，否则 SetCursor 静默失败
            var cursorMeta = Read("_Project/Art/UI/cursor_hand.png.meta");
            var cursorCode = Src("CursorFeedback.cs");
            Need(Regex.IsMatch(cursorMeta, @"^\s*isReadable:\s*1\s*$", RegexOptions.Multiline)
                 && cursorCode.Contains("MakeReadableHandCursor")
                 && cursorCode.Contains("!handCursor.isReadable"),
                "手形光标导入可读 + 运行时可读兜底（编辑器与 exe 一致）");

            // ⑩ 发布版开局自动拉起 Athena 服务（不再让玩家找 Start-Athena.ps1）
            var autoLaunch = Src("AthenaServiceAutoLauncher.cs");
            Need(autoLaunch.Contains("RuntimeInitializeLoadType.BeforeSceneLoad")
                 && autoLaunch.Contains("ATHENA_RELEASE_DIR")
                 && autoLaunch.Contains("ATHENA_AUTOSTART=OK")
                 && autoLaunch.Contains("Start-Athena.ps1")
                 && autoLaunch.Contains("-Device")
                 && autoLaunch.Contains("18767"), "Athena 服务自动拉起（开局/环境变量/设备模式/端口）");
            Need(!overlay.Contains("请先运行 Start-Athena.ps1"), "校准界面不再提示玩家自己找脚本");

            Debug.Log("[PaperCoffin] PARITY_AUDIT=OK rebindables=" + bound
                      + " eventReattachers=" + reattached
                      + " spiritLights=" + spiritMask
                      + " buildScene0=Calibration"
                      + " modeButtons=inside(128/36)"
                      + " altar=off statusFont=24 candleFearDim=on");
        }
    }
}
