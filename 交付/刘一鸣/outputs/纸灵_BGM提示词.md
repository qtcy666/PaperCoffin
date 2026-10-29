# 《纸灵》BGM 生成提示词（Udio / Suno 通用）

> 适用：Udio（https://www.udio.com）、Suno（需网络可达时）
> 用法：复制【英文提示词】整段粘贴到 Create 提示框 → 勾选 **Instrumental**（纯音乐）→ 点击生成。
> 提示词末尾统一加了 `loopable`（可循环）和 `video game background music`，方便做游戏内循环。

---

## 〇、使用小贴士

1. **语言**：Udio 界面是英文，但提示词**中英文都支持**。英文效果通常更稳，故以下以英文为主，附中文释义。
2. **纯音乐**：创建时务必勾选 `Instrumental`（无歌词），避免 AI 乱唱。
3. **时长**：优先选最长时长（约 5 分钟），游戏循环素材更充足；也可以先生成 32 秒短版试风格。
4. **循环处理**：生成的音乐不是无缝循环，下载后用 Audacity 裁成 loop（找波形过零点裁剪 + 交叉淡化 100–200ms）。
5. **多版本**：同一提示词生成 2–4 次，选风格最贴合的。
6. **风格标签**：Udio 很吃风格标签（genre tags），提示词里的 `chinese folk horror`、`dark ambient` 等标签词越多，风格越稳定。

---

## 一、主菜单 / 标题界面

**【用途】** 游戏标题、加载界面
**【英文提示词】**
```
Haunting minimalist Chinese folk ambient loop, ink on paper, burning incense, distant wind, dark temple atmosphere, mysterious, slow, atmospheric, no vocals, instrumental, eerie drone, loopable, video game menu background music
```
**【中文释义】** 阴森简约的中国民乐氛围循环，墨纸、燃香、远风、幽暗庙宇气息，神秘缓慢、无人声、循环，游戏菜单背景音乐

---

## 二、起始卧室（苏醒 / 教程）

**【用途】** 玩家刚醒来、教程阶段
**【英文提示词】**
```
Dark ambient horror intro, waking up in an unknown room, flickering candlelight, heavy breathing atmosphere, paper whispers, low strings, uneasy minimal piano, slow buildup, subtle dread, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 黑暗恐怖氛围开场，陌生房间苏醒、烛火摇曳、沉重呼吸感、纸页低语、低弦乐、不安极简钢琴、缓慢推进、潜藏恐惧

---

## 三、主厅（尸体 / 纸条 / 香火）

**【用途】** 主厅探索——全游戏最核心的常驻场景
**【英文提示词】**
```
Chinese funeral folk horror, paper effigies standing in a dim hall, burning incense smoke, mournful erhu melody, dark temple drone, creaking wood, suspenseful, slow, dark ambient, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 中国丧葬民俗恐怖，昏暗厅堂中的纸人、燃香烟雾、哀怨二胡、庙宇低频铺底、木头吱呀、悬疑缓慢

---

### 3.1 变体 A · 恐怖强化版（若标准版不够恐怖）

**【用途】** 主厅常驻，恐怖度约 7/10
**【中文提示词】**
```
阴森恐怖的中国丧葬配乐，鬼魅的女性低语与叹息若隐若现，断断续续的不和谐二胡旋律，忽高忽低的诡异音调，远处尖锐的磬声与铃铛，纸人窸窣作响，低频心跳般的闷响持续不断，突然的静默，随后响起干涩的摩擦声，空旷宅院的风声，压迫感十足，稀疏编配，纯音乐，无人声，可无限循环，游戏背景音乐
```
**【英文提示词】**
```
Eerie Chinese funeral horror underscore, ghostly female whispers and sighs fading in and out, dissonant fragmented erhu melody, unsettling wavering pitch, sharp distant bells and singing bowls, rustling paper figures, low heartbeat thump sustained, sudden silence drops, dry scraping sounds, hollow courtyard wind, oppressive dread, sparse arrangement, instrumental, no vocals, seamless loop, video game background music
```

### 3.2 变体 B · 戏曲嚎唱版（中式恐怖拉满）

**【用途】** 祠堂 / 纸灵主题，恐怖度约 9/10
**【重要提示】** 嚎唱是人声唱腔，**描述里不要写「无人声/纯音乐」**，否则 AI 不会生成唱腔。
**【中文提示词】**
```
阴森的中国丧葬恐怖配乐，若隐若现的戏曲嚎唱，哀怨刺耳的京胡旋律，女声拖长音的哭腔唱段，忽远忽近的鬼魅吟唱，低沉堂鼓与铜钹闷响，尖锐的锣声突然炸响，纸人窸窣作响，幽深的宅院风声，诡异压迫的灵异氛围，稀疏编配，可无限循环，游戏背景音乐
```
**【英文提示词】**
```
Eerie Chinese funeral horror underscore, ghostly opera wailing howls fading in and out, shrill piercing jinghu fiddle, female vocal cries with long drawn-out wailing notes, demonic chanting approaching and receding, low ceremonial drum and cymbal thuds, sudden sharp gong crashes, rustling paper, hollow wind, oppressive supernatural dread, sparse arrangement, instrumental with ghostly vocal wails, seamless loop, video game background music
```

### 3.3 变体 C · 纸灵逼近 · 嚎唱高潮（追逐 / 中堂开场）

**【用途】** 纸灵靠近、中堂仪式被撞门、追逐前奏，恐怖度 10/10
**【中文提示词】**
```
恐怖戏曲嚎唱高潮，刺耳的女声嚎唱由远及近，京胡尖锐嘶鸣，锣鼓急促敲击，堂鼓重锤连击，疯狂哭腔与嘶吼，鬼魅的吟笑声，心跳加速，突然的刺耳炸响，纸灵逼近的极致压迫感，恐怖至极
```

---

## 四、书房（古籍 / 线索）

**【用途】** 书房读《物灵考》、翻书找线索
**【英文提示词】**
```
Quiet ancient study ambience, rustling paper pages, dust in candlelight, soft guqin plucks, subtle tension, scholarly dark atmosphere, slow minimal, mysterious, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 静谧古书房氛围，翻纸页声、烛光浮尘、古琴轻拨、隐伏张力、学者式幽暗气氛、缓慢极简

---

## 五、祠堂（牌位 / 族谱 / 闪回）

**【用途】** 祠堂探索、读祖籍、闪回惊吓前
**【英文提示词】**
```
Ancestral hall horror, rows of spirit tablets, wind chimes, ghostly opera whispers, gongs and temple bells at distance, oppressive ceremonial atmosphere, eerie drone, minor key, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 祠堂恐怖，排排牌位、风铃、鬼魅戏曲低语、远处锣与庙钟、压迫性仪式气氛、阴沉小调

---

## 六、厨房（潮湿 / 密闭）

**【用途】** 厨房探索（水缸、火炉、回收香）
**【英文提示词】**
```
Damp kitchen ambience, crackling fire, dripping water, cramped dark space, low dread, claustrophobic horror, minor percussion, hollow wood sounds, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 潮湿厨房氛围，柴火噼啪、滴水声、逼仄黑暗空间、深层恐惧、幽闭恐怖、低沉打击

---

## 七、枯井（回音 / 投掷骷髅头）

**【用途】** 后院枯井，投掷骷髅头触发巨响后
**【英文提示词】**
```
Empty dry well, hollow echoes, falling bones, dark hollow drone, single distant bell, cavern reverb, ominous stillness, horror ambient, sparse, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 枯井空旷、空洞回响、落骨之声、幽深低频、远方孤钟、洞穴混响、凶兆般寂静

---

## 八、主卧室（日记 / 真相）

**【用途】** 读男主人日记、揭晓悲剧真相
**【英文提示词】**
```
Melancholic sad ambient, crying violin, faded memories, dying candle, hopeless atmosphere, gentle heartbreaking melody, dark folk dirge, slow, emotional, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 哀伤氛围，哭泣般小提琴、褪色记忆、将熄的烛、无望气息、心碎的旋律、黑暗民间挽歌

---

## 九、中堂仪式（高潮 / 诵经加速）

**【用途】** 仪式进行、纸灵撞门、千钧一发
**【英文提示词】**
```
Ritual ceremony horror, chanting monks, red paper talismans, frantic drumming crescendo, temple bells, rising dread, dark choral voices, intense buildup, ceremonial gongs, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 仪式恐怖，诵经声、红纸符箓、狂乱鼓点渐强、庙钟、恐惧攀升、黑暗合唱、紧张推进

---

## 十、追逐战（纸灵追逐）

**【用途】** 被纸灵追逐、逃命、岔路抉择
**【英文提示词】**
```
Intense chase horror, fast heartbeat drums, frantic percussion, screeching strings, panic, running footsteps, high tension, aggressive dark percussion, breathless, fast tempo, instrumental, no vocals, loopable, video game chase music
```
**【中文释义】** 激烈追逐恐怖，急促心跳鼓、狂乱打击、尖叫弦乐、恐慌奔跑、高度紧张、急促节拍

---

## 十一、惊吓 Sting（跳吓音效）

**【用途】** 固定惊吓、纸灵扑脸瞬间
**【英文提示词】**
```
Horror sting jump scare, sudden loud dissonant hit, screeching strings, sharp bang, silence drop, 3 seconds, terrifying impact, loud crash, short
```
**【中文释义】** 恐怖跳吓刺音，突发的刺耳和弦、尖叫弦乐、猛烈撞击、随即静默，3 秒短音

---

## 十二、纸灵主题（怪物出场）

**【用途】** 纸灵靠近、无目标游荡时的专属主题
**【英文提示词】**
```
Monster theme horror, paper creature whispering, distorted throaty vocal, tearing paper, low growling drone, creepy entity approach, unsettling, dark ambient, organic textures, no vocals, instrumental, loopable, video game background music
```
**【中文释义】** 怪物主题，纸制生物低语、扭曲喉音、撕纸声、低吼 drone、诡异存在逼近、不安

---

## 十三、结局一（画圆睛 / 诡异延续）

**【用途】** 画圆睛结局演出
**【英文提示词】**
```
Unsettling calm ending, empty courtyard, burnt paper ashes, faint chinese melody, hollow peace, melancholic haunting, slow fade out, sparse piano, ghostly, no vocals, instrumental, video game ending music
```
**【中文释义】** 诡异的平静结尾，空庭院、烧尽的纸灰、隐约民乐、空洞的安宁、忧郁萦绕、缓慢淡出

---

## 十四、结局二（画闭睛 / 解脱新生）

**【用途】** 画闭睛结局演出
**【英文提示词】**
```
Hopeful dark ending, morning breeze, opening heavy doors, warm light strings, gentle resolution, sad but relieved, soft fade to silence, emotional, no vocals, instrumental, video game ending music
```
**【中文释义】** 带着希望与黑暗的结尾，晨风、推开沉重大门、温暖明亮的弦乐、温柔的释然、哀而不伤、淡出

---

## 附：快速对照表

| # | 场景 | 关键词速查（英文） | 情绪基调 |
|---|---|---|---|
| 1 | 主菜单 | chinese folk ambient, incense, mysterious | 神秘阴沉 |
| 2 | 起始卧室 | dark ambient, candle, paper whispers | 压抑不安 |
| 3 | 主厅 | funeral folk horror, erhu, paper effigies | 哀怨悬疑 |
| 4 | 书房 | quiet study, guqin, rustling pages | 静谧紧张 |
| 5 | 祠堂 | ancestral hall, opera whispers, bells | 阴森庄重 |
| 6 | 厨房 | damp, claustrophobic, dripping water | 潮湿幽闭 |
| 7 | 枯井 | dry well, hollow echoes, single bell | 空旷凶兆 |
| 8 | 主卧室 | sad violin, dying candle, dirge | 悲伤绝望 |
| 9 | 中堂 | chanting, drumming crescendo, talismans | 仪式高潮 |
| 10 | 追逐 | heartbeat drums, frantic, screeching | 急促惊恐 |
| 11 | Sting | jump scare, dissonant hit, 3s | 瞬间惊吓 |
| 12 | 纸灵 | paper whisper, growling drone | 诡异逼近 |
| 13 | 结局一 | empty courtyard, burnt ashes | 诡异平静 |
| 14 | 结局二 | morning breeze, warm strings | 解脱释然 |
