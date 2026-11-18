"""生成《3D 关卡工程缺陷与解决方案》PDF。"""
import os
from reportlab.lib.pagesizes import A4
from reportlab.lib.units import mm
from reportlab.lib import colors
from reportlab.lib.styles import ParagraphStyle
from reportlab.lib.enums import TA_LEFT, TA_CENTER
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import (
    SimpleDocTemplate, Paragraph, Spacer, Table, TableStyle,
    PageBreak, KeepTogether, HRFlowable,
)

# ---------- 字体 ----------
FONT_REG = "/System/Library/Fonts/Supplemental/Arial Unicode.ttf"
FONT_HEI = "/System/Library/Fonts/STHeiti Light.ttc"
FONT_HEI_B = "/System/Library/Fonts/STHeiti Medium.ttc"

reg_ok = False
try:
    pdfmetrics.registerFont(TTFont("Hei", FONT_HEI, subfontIndex=0))
    pdfmetrics.registerFont(TTFont("HeiB", FONT_HEI_B, subfontIndex=0))
    reg_ok = True
except Exception:
    reg_ok = False

if not reg_ok:
    pdfmetrics.registerFont(TTFont("Hei", FONT_REG))
    pdfmetrics.registerFont(TTFont("HeiB", FONT_REG))

BODY, BOLD = "Hei", "HeiB"

# ---------- 颜色 ----------
INK = colors.HexColor("#1d1a18")
MUTED = colors.HexColor("#6b6259")
ACCENT = colors.HexColor("#8c2f24")
RULE = colors.HexColor("#c9beb2")
TH_BG = colors.HexColor("#2a2422")
TH_FG = colors.HexColor("#f2eae2")
ROW_ALT = colors.HexColor("#f7f3ee")
P0_BG = colors.HexColor("#f3d9d4")
P1_BG = colors.HexColor("#f7e8cf")
P2_BG = colors.HexColor("#e7eee3")

# ---------- 样式 ----------
S = {}
S["title"] = ParagraphStyle("title", fontName=BOLD, fontSize=22, leading=30,
                            textColor=INK, alignment=TA_LEFT, spaceAfter=6)
S["subtitle"] = ParagraphStyle("subtitle", fontName=BODY, fontSize=12.5, leading=19,
                               textColor=MUTED, spaceAfter=4)
S["h1"] = ParagraphStyle("h1", fontName=BOLD, fontSize=14.5, leading=21,
                         textColor=ACCENT, spaceBefore=14, spaceAfter=7)
S["h2"] = ParagraphStyle("h2", fontName=BOLD, fontSize=11.5, leading=17,
                         textColor=INK, spaceBefore=10, spaceAfter=4)
S["body"] = ParagraphStyle("body", fontName=BODY, fontSize=9.6, leading=15.4,
                           textColor=INK, wordWrap="CJK", spaceAfter=5)
S["small"] = ParagraphStyle("small", fontName=BODY, fontSize=8.4, leading=12.6,
                            textColor=MUTED, wordWrap="CJK")
S["cell"] = ParagraphStyle("cell", fontName=BODY, fontSize=8.3, leading=12.2,
                           textColor=INK, wordWrap="CJK")
S["cellb"] = ParagraphStyle("cellb", fontName=BOLD, fontSize=8.3, leading=12.2,
                            textColor=INK, wordWrap="CJK")
S["cellh"] = ParagraphStyle("cellh", fontName=BOLD, fontSize=8.3, leading=12.2,
                            textColor=TH_FG, wordWrap="CJK")
S["mono"] = ParagraphStyle("mono", fontName=BODY, fontSize=7.9, leading=12.0,
                           textColor=colors.HexColor("#3a322c"), wordWrap="CJK",
                           leftIndent=8, backColor=colors.HexColor("#f2eee9"),
                           borderPadding=6, spaceBefore=3, spaceAfter=7)
S["bullet"] = ParagraphStyle("bullet", parent=S["body"], leftIndent=12, bulletIndent=2,
                             spaceAfter=3)


def P(text, style="body"):
    return Paragraph(text, S[style])


def rule(space_before=6, space_after=8):
    return HRFlowable(width="100%", thickness=0.6, color=RULE,
                      spaceBefore=space_before, spaceAfter=space_after)


def table(data, widths, header=True, zebra=True, extra=None):
    rows = []
    for r_i, row in enumerate(data):
        cells = []
        for c in row:
            if isinstance(c, str):
                cells.append(P(c, "cellh" if (header and r_i == 0) else "cell"))
            else:
                cells.append(c)
        rows.append(cells)
    t = Table(rows, colWidths=widths, repeatRows=1 if header else 0, hAlign="LEFT")
    style = [
        ("VALIGN", (0, 0), (-1, -1), "TOP"),
        ("TOPPADDING", (0, 0), (-1, -1), 5),
        ("BOTTOMPADDING", (0, 0), (-1, -1), 5),
        ("LEFTPADDING", (0, 0), (-1, -1), 6),
        ("RIGHTPADDING", (0, 0), (-1, -1), 6),
        ("LINEBELOW", (0, 0), (-1, -1), 0.4, colors.HexColor("#ddd4c9")),
        ("BOX", (0, 0), (-1, -1), 0.6, RULE),
    ]
    if header:
        style += [("BACKGROUND", (0, 0), (-1, 0), TH_BG)]
    if zebra:
        for i in range(1 if header else 0, len(rows)):
            if (i % 2) == 0:
                style.append(("BACKGROUND", (0, i), (-1, i), ROW_ALT))
    if extra:
        style += extra
    t.setStyle(TableStyle(style))
    return t


def sev_chip(sev):
    color = {"P0": P0_BG, "P1": P1_BG, "P2": P2_BG}.get(sev, colors.white)
    return Paragraph(
        f'<font color="#7a2318"><b>{sev}</b></font>',
        ParagraphStyle("chip", fontName=BOLD, fontSize=8.4, leading=12,
                       alignment=TA_CENTER, backColor=color,
                       borderPadding=(3, 2, 3, 2)),
    )


def footer(canvas, doc):
    canvas.saveState()
    canvas.setFont(BODY, 7.8)
    canvas.setFillColor(MUTED)
    canvas.drawString(20 * mm, 12 * mm, "《纸灵》PaperCoffin · 3D 关卡工程缺陷与解决方案")
    canvas.drawRightString(190 * mm, 12 * mm, f"{doc.page}")
    canvas.setStrokeColor(RULE)
    canvas.setLineWidth(0.4)
    canvas.line(20 * mm, 15 * mm, 190 * mm, 15 * mm)
    canvas.restoreState()


# ---------- 内容 ----------
story = []

story.append(P("《纸灵》3D 关卡工程", "title"))
story.append(P("缺陷清单与解决方案", "title"))
story.append(Spacer(1, 4))
story.append(P("PaperCoffin · B_关卡内容 / PR #7 · Unity 6000.6.6f1", "subtitle"))
story.append(rule(4, 12))

meta = [
    ["评估对象", "PR #7「[W12-B] 纸灵 3D 对峙全流程接入与 Unity 工程同步」<br/>分支 origin/郑瑞航 · Issue #6"],
    ["评估方式", "仓库静态核查（manifest / ProjectVersion / 文件树 / git grep）+ Unity 官方 Release API 实测"],
    ["评估日期", "2026-11-18"],
    ["缺陷总数", "10 项（P0 三项 / P1 四项 / P2 三项）"],
    ["总体结论", "作为个人演示工程可用；作为团队交付件不具备可复现性，需按下文 S1–S3 处置"],
]
story.append(table(meta, [30 * mm, 140 * mm], header=False, zebra=False))
story.append(Spacer(1, 10))

# 一、结论摘要
story.append(P("一、结论摘要", "h1"))
story.append(P(
    "该工程在<b>内容与视觉层面</b>具备明确价值：3D 纸灵双形态模型、三段瞬移对峙、URP 景深光影，"
    "是当前 2D 融合版所不具备的表现力。但在<b>工程可复现性</b>上存在三项阻断级缺陷，"
    "导致除提交者本人外，团队任何成员与验收方均无法打开、编译或运行该工程。"))
story.append(P("三项阻断级缺陷："))
story.append(P("<b>①</b> Unity 6000.6.6f1 在中国大陆网络下无法通过官方渠道获取（实测 CDN 返回 404）；", "bullet"))
story.append(P("<b>②</b> 依赖仓库外的本地包 <font color='#7a2318'>com.papercoffin.eegstress</font>，该路径在仓库中不存在；", "bullet"))
story.append(P("<b>③</b> 仓库中无任何构建产物，工程从未被证明可运行。", "bullet"))
story.append(Spacer(1, 3))
story.append(P(
    "处置建议：<b>成果保留、版本不迁移</b>。由提交者完成构建产物与依赖补齐（S1，约 40 分钟），"
    "再以素材导出方式并入 2022.3 主线（S2），Unity 6 工程本身仅作为演示与素材来源，不作为交付主线。"))

# 二、评估依据
story.append(P("二、评估依据", "h1"))
basis = [
    ["依据项", "核查位置", "结果"],
    ["Unity 编辑器版本", "ProjectSettings/ProjectVersion.txt", "6000.6.6f1 (d20c9ac777da)"],
    ["版本发布状态", "services.api.unity.com 官方 Release API", "已发布 2026-10-15，stream = SUPPORTED（非 LTS）"],
    ["官方下载可达性", "download.unity3d.com → 302 → download.unitychina.cn", "中国区 CDN 返回 HTTP 404"],
    ["依赖清单", "Packages/manifest.json", "官方包 30+ 项；1 项仓库外本地包"],
    ["本地包存在性", "git ls-tree 全仓检索 03_EEG", "0 个文件；本地工作区亦无该目录"],
    ["脑机数据链路", "git grep BCIClient / TcpClient / 9000", "无客户端实现；9000 仅出现于场景与 MansionBuilder"],
    ["构建产物", "全仓检索 .app / .zip / Builds", "无"],
]
story.append(table(basis, [36 * mm, 78 * mm, 56 * mm]))

# 三、缺陷清单
story.append(P("三、缺陷清单", "h1"))
story.append(P(
    "严重度定义：<b>P0</b> 阻断交付（他人无法复现或工程不可运行）；"
    "<b>P1</b> 严重（限制协作、验收或长期维护）；<b>P2</b> 一般（可记录后择机处理）。"))

defs = [
    ("D-01", "P0", "Unity 版本非 LTS 且国内无法获取",
     "ProjectVersion 为 6000.6.6f1；官方 API 显示 stream = SUPPORTED、recommended = false；"
     "直链被 302 至 download.unitychina.cn 后返回 404。",
     "团队其他成员（含验收方）无法安装同版本编辑器，工程不可复现。一旦提交者机器损坏或重装，"
     "工程将无法再次打开。"),
    ("D-02", "P0", "依赖仓库外本地包",
     "manifest.json 含 <font face='Hei'>\"com.papercoffin.eegstress\": \"file:../../../03_EEG/unity_package/EEGStress\"</font>；"
     "全仓检索 03_EEG 为 0 个文件，本地工作区亦不存在该目录。",
     "干净克隆后 Unity 包解析失败，工程无法编译；即使装好 Unity 6.6 也无法进入可运行状态。"),
    ("D-03", "P0", "无构建产物",
     "全仓无 .app / .zip / Builds 目录；仅 4 个场景与源码。",
     "工程从未被证明可运行，玩家可玩性当前为 0；答辩无法用该工程演示，只能依赖提交者本机现场运行。"),
    ("D-04", "P1", "单点故障：工程绑死单机",
     "上述 D-01 + D-02 叠加，形成“仅提交者本机可用”的状态。",
     "项目资产（266 文件、+213,763 行）缺乏冗余；一次系统重装即造成不可逆损失。"),
    ("D-05", "P1", "与主线版本永久分叉",
     "主线为 Unity 2022.3.62f3c1 / URP 14；本工程为 6000.6.6f1 / URP 17.6.0。",
     "两份工程无法互相打开，也无法合并；材质与 Shader 不互通，3D 内容不能直接进入交付主线。"),
    ("D-06", "P1", "脑机数据链路缺失",
     "工程含 CalibrationOverlay、StressAmbientBar、HotspotCalibrator、BciModeTests，"
     "但 git grep 未发现 BCIClient / TcpClient / 串口读取实现；9000 端口仅在场景与编辑器脚本中出现。",
     "压力条与校准层缺少真实数据源，纯脑机模式未闭环；与课程核心（脑机交互）未真正打通。"),
    ("D-07", "P1", "验收不可复现",
     "D-01、D-02 导致外部无法打开工程；D-03 导致无包可跑。",
     "课程若要求源代码可复现或现场运行，该项不满足；评审方只能阅读 diff。"),
    ("D-08", "P2", "素材来源与授权记录缺失",
     "Art/Spirit3D 下含 FBX 与烘焙贴图，仓库内无素材来源清单与授权说明。",
     "团队自产与外部素材无法区分，存在后续授权争议与复用障碍（不影响当前交付）。"),
    ("D-09", "P2", "敏感文件误提交",
     "仓库根目录存在 cookies.txt。",
     "私有仓库风险有限，但属不良实践；若仓库转公开将直接泄露。"),
    ("D-10", "P2", "缺少构建与依赖说明",
     "B_关卡内容/docs 有玩法与美术清单，无“如何打开/如何构建/依赖哪些外部包”文档。",
     "新成员与验收方缺少上手路径，进一步放大 D-01 与 D-02 的影响。"),
]

rows = [["编号", "级别", "缺陷", "证据", "影响"]]
for d in defs:
    rows.append([d[0], sev_chip(d[1]), d[2], d[3], d[4]])

extra = []
for i, d in enumerate(defs, start=1):
    extra.append(("BACKGROUND", (1, i), (1, i), {"P0": P0_BG, "P1": P1_BG, "P2": P2_BG}[d[1]]))
story.append(table(rows, [13 * mm, 11 * mm, 30 * mm, 58 * mm, 58 * mm], extra=extra))
story.append(Spacer(1, 6))
story.append(P("注：证据均来自仓库静态检索与官方 API 实测，核查命令见附录 A。", "small"))

# 四、风险矩阵
mx = [
    ["风险维度", "当前状态", "若不做处置", "处置后"],
    ["可复现性", "<font color='#7a2318'><b>不满足</b></font>", "验收无法进行", "满足（出包 + 补包后）"],
    ["资产安全", "<font color='#7a2318'><b>单点</b></font>", "重装即丢失", "多副本（包 + 安装包 + 素材导出）"],
    ["协作效率", "<font color='#8a5a1e'><b>受限</b></font>", "只能读 diff", "可编译、可复现问题"],
    ["版本一致性", "<font color='#8a5a1e'><b>分叉</b></font>", "长期维护成本上升", "主线统一 2022.3，3D 作素材"],
    ["脑机闭环", "<font color='#8a5a1e'><b>未打通</b></font>", "核心卖点缺失", "主线已闭环，无需重复建设"],
    ["玩家可玩性", "<font color='#7a2318'><b>0</b></font>", "无演示物", "出包即可运行"],
]
story.append(KeepTogether([P("四、风险矩阵", "h1"), table(mx, [30 * mm, 34 * mm, 48 * mm, 58 * mm])]))

# 五、解决方案
story.append(P("五、解决方案", "h1"))
story.append(P(
    "按“先止血、再归位、后统一”三段推进。S1 在 24 小时内完成，用于消除 P0；"
    "S2 在 3 天内完成，用于把 3D 内容转为可复用素材；S3 在交付前完成，用于统一交付口径。"))

story.append(P("S1 · 立即止血（24 小时内）", "h2"))
s1 = [
    ["#", "动作", "责任人", "工时", "验收标准"],
    ["S1-1", "在 Unity 6.6 中执行 Mac 构建（Universal），上传至独立 Release", "郑瑞航", "20 min",
     "解压后双击可运行，进入对峙场景"],
    ["S1-2", "将 5 GB 安装包 Unity-6000.6.6f1.pkg 备份至团队网盘，记录 SHA256", "郑瑞航", "15 min",
     "团队可下载并校验"],
    ["S1-3", "把 EEGStress 包提交进仓库，manifest 改为仓库内相对路径", "郑瑞航", "10 min",
     "干净克隆后无包解析错误"],
    ["S1-4", "在 PR #7 描述中注明 Unity 版本、构建命令、外部依赖", "郑瑞航", "5 min",
     "文档含可复现步骤"],
]
story.append(table(s1, [12 * mm, 72 * mm, 16 * mm, 14 * mm, 46 * mm]))
story.append(Spacer(1, 4))
story.append(P(
    "完成 S1 后，P0 三项解除：有可运行产物、有安装包备份、外部可编译。风险等级由“高”降至“中”。", "small"))

story.append(P("S2 · 素材归位（3 天内）", "h2"))
s2 = [
    ["#", "动作", "责任人", "工时", "验收标准"],
    ["S2-1", "导出 3D 对峙所需资产：双形态 FBX、烘焙贴图、材质参数表", "郑瑞航", "60 min",
     "FBX + 贴图 + 参数说明齐全"],
    ["S2-2", "在 2022.3 主线中重建 URP Volume（DoF/Bloom/Vignette/Grain），对齐观感", "刘一鸣", "4 h",
     "截图对比一致"],
    ["S2-3", "将 Ghost3DConfrontationDirector 的状态机移植到主线对峙流程", "刘一鸣", "4 h",
     "对峙可跑通，PLAYTEST_PASS"],
    ["S2-4", "接入脑机数据（复用主线 BCIClient 链路），替换模拟数据", "刘一鸣", "2 h",
     "真机压力驱动对峙氛围"],
]
story.append(table(s2, [12 * mm, 72 * mm, 16 * mm, 14 * mm, 46 * mm]))
story.append(Spacer(1, 4))
story.append(P(
    "S2 的目标不是“把 Unity 6 工程搬过来”，而是“把可迁移的部分拿出来重装”。"
    "FBX 跨版本兼容，URP 参数需按 2022.3 的 URP 14 重新配置，状态机逻辑可直接移植。", "small"))

s3 = [
    ["#", "动作", "责任人", "工时", "验收标准"],
    ["S3-1", "交付主线确定为 2022.3.62f3c1 融合版，Release 标注构建环境", "刘一鸣", "10 min",
     "Release 说明含版本与环境"],
    ["S3-2", "3D 工程定位为“技术演示分支”，在 README 中单独说明其版本要求与用途", "刘一鸣", "15 min",
     "README 有分支说明表"],
    ["S3-3", "仓库根 cookies.txt 删除并加入 .gitignore", "刘一鸣", "5 min",
     "git ls-files 无该文件"],
    ["S3-4", "补“3D 素材来源与授权”清单（团队自产 / 外部素材分离）", "吴宇桐", "20 min",
     "清单覆盖 Art/Spirit3D 全部资产"],
]
story.append(KeepTogether([P("S3 · 交付口径统一（交付前）", "h2"),
                          table(s3, [12 * mm, 72 * mm, 16 * mm, 14 * mm, 46 * mm])]))

# 六、方案对比
story.append(P("六、两条路线的取舍", "h1"))
cmp_rows = [
    ["对比项", "路线 A：迁移到 Unity 6.6", "路线 B：素材并入 2022.3 主线（推荐）"],
    ["获取编辑器", "5 GB，国内需代理，团队 4 人各装一次", "无需新装"],
    ["工程可编译", "需先补 EEGStress 包", "主线已可编译"],
    ["脑机链路", "需重写客户端，重新联调", "已闭环，直接复用"],
    ["视觉收益", "完整 3D 对峙", "3D 对峙（素材移植）"],
    ["工期", "3–5 天（含环境与联调）", "1 天"],
    ["长期维护", "非 LTS（技术流），支持周期约 1 年", "LTS 分支，团队已有环境可维护"],
    ["交付风险", "高（版本 + 缺包）", "低"],
]
story.append(table(cmp_rows, [30 * mm, 68 * mm, 72 * mm]))
story.append(Spacer(1, 4))
story.append(P(
    "结论：路线 B 以约五分之一的工期取得同等视觉收益，并保留主线可维护性。"
    "路线 A 仅在其 3D 内容无法导出（如依赖 Unity 6 专有特性）时才考虑。", "small"))

# 七、行动清单
story.append(P("七、行动清单（可直接派发）", "h1"))
todo = [
    ["优先级", "事项", "责任人", "截止", "状态"],
    ["1", "S1-1 出 Mac 构建包并发 Release", "郑瑞航", "11-19", "待办"],
    ["2", "S1-2 备份安装包 + 记录校验值", "郑瑞航", "11-19", "待办"],
    ["3", "S1-3 提交 EEGStress 包并改相对路径", "郑瑞航", "11-19", "待办"],
    ["4", "S2-1 导出 FBX / 贴图 / 材质参数", "郑瑞航", "11-21", "待办"],
    ["5", "S2-2 / S2-3 / S2-4 移植与联调", "刘一鸣", "11-22", "待办"],
    ["6", "S3-1 / S3-2 交付口径与 README 更新", "刘一鸣", "交付前", "待办"],
    ["7", "S3-3 删除 cookies.txt", "刘一鸣", "11-19", "待办"],
    ["8", "S3-4 素材来源与授权清单", "吴宇桐", "11-21", "待办"],
]
story.append(table(todo, [14 * mm, 74 * mm, 18 * mm, 18 * mm, 16 * mm]))
story.append(Spacer(1, 8))
story.append(P(
    "本清单的 S1 三项建议在 24 小时内完成——它们不依赖任何技术判断，只取决于是否执行，"
    "且直接决定成果是否会因一次系统重装而丢失。"))

# 附录
story.append(PageBreak())
story.append(P("附录 A · 核查命令与实测输出", "h1"))

story.append(P("A.1 Unity 版本与发布状态", "h2"))
story.append(P(
    "$ curl -s 'services.api.unity.com/unity/editor/release/v1/releases?limit=1&amp;version=6000.6.6'<br/>"
    "version = 6000.6.6f1<br/>"
    "stream = SUPPORTED<br/>"
    "releaseDate = 2026-10-15T10:53:45.590Z<br/>"
    "recommended = False<br/><br/>"
    "对比 2022.3.62f3：stream = LTS", "mono"))

story.append(P("A.2 官方下载可达性（中国大陆网络）", "h2"))
story.append(P(
    "$ curl -I https://download.unity3d.com/download_unity/d20c9ac777da/<br/>&nbsp;&nbsp;&nbsp;&nbsp;MacEditorInstallerArm64/Unity-6000.6.6f1.pkg<br/>"
    "HTTP/1.1 302 Moved Temporarily<br/>"
    "Location: https://download.unitychina.cn/download_unity/d20c9ac777da/...<br/><br/>"
    "$ curl -I https://download.unitychina.cn/download_unity/d20c9ac777da/<br/>&nbsp;&nbsp;&nbsp;&nbsp;.../Unity-6000.6.6f1.pkg<br/>"
    "HTTP/2 404", "mono"))
story.append(P(
    "说明：境外网络可正常下载（Apple Silicon 5.01 GB / Intel 5.04 GB）。"
    "中国大陆网络下被 302 至国区 CDN，该 CDN 未同步此版本。", "small"))

story.append(P("A.3 依赖与本地包", "h2"))
story.append(P(
    "$ git show origin/郑瑞航:B_关卡内容/PaperCoffin/Packages/manifest.json<br/>"
    "&nbsp;&nbsp;\"com.papercoffin.eegstress\": \"file:../../../03_EEG/unity_package/EEGStress\"<br/><br/>"
    "$ git ls-tree -r --name-only origin/郑瑞航 | grep -c 03_EEG<br/>"
    "0", "mono"))

story.append(P("A.4 脑机链路检索", "h2"))
story.append(P(
    "$ git grep -lE 'BCIClient|EegClient|BrainClient|TcpClient' origin/郑瑞航 -- B_关卡内容/PaperCoffin/Assets/_Project<br/>"
    "（无结果）<br/><br/>"
    "$ git grep -l '9000' origin/郑瑞航 -- B_关卡内容/PaperCoffin/Assets/_Project<br/>"
    "Editor/MansionBuilder.cs<br/>"
    "Scenes/Mansion.unity", "mono"))

story.append(P("A.5 工程体量", "h2"))
story.append(P(
    "$ git diff --name-only c664898...origin/郑瑞航 | wc -l<br/>"
    "266<br/><br/>"
    "分布：B_关卡内容/PaperCoffin 263 项，B_关卡内容/docs 3 项。未触及 A_核心代码 / C_美术资产 / D_文档与交付。", "mono"))

story.append(P("A.6 构建产物", "h2"))
story.append(P(
    "$ git ls-tree -r --name-only origin/郑瑞航 | grep -icE '\\.(app|zip)$'<br/>"
    "0", "mono"))

story.append(Spacer(1, 8))
story.append(rule(6, 8))
story.append(P(
    "本文档基于 2026-11-18 的仓库状态与官方 API 实测。若提交者补充构建产物或依赖包，"
    "相应缺陷可在复核后关闭。", "small"))

# ---------- 生成 ----------
out_dir = "outputs/技术评估"
os.makedirs(out_dir, exist_ok=True)
out_path = os.path.join(out_dir, "纸灵_3D工程_缺陷与解决方案_v1.pdf")

doc = SimpleDocTemplate(
    out_path, pagesize=A4,
    leftMargin=20 * mm, rightMargin=20 * mm,
    topMargin=20 * mm, bottomMargin=20 * mm,
    title="《纸灵》3D 关卡工程 缺陷清单与解决方案",
    author="刘一鸣",
    subject="PR #7 工程评估",
)
doc.build(story, onFirstPage=footer, onLaterPages=footer)
print("written:", out_path, os.path.getsize(out_path), "bytes")
