using System.Collections.Generic;

namespace PaperCoffin.MVP
{
    /// <summary>由 DialogueToCode 从 Assets/Dialogue/*.csv 自动生成，勿手改。</summary>
    public static class MVPStoryData
    {
        public class L { public string speaker; public int mood; public string text; public string voice; }
        public static readonly Dictionary<string, List<L>> Data = new Dictionary<string, List<L>>
        {
            { "intro_bedroom", new List<L> {
                new L { speaker = "", mood = 0, text = "头很沉。像在水底憋了很久的气，忽然被人捞上来。", voice = "voice_001" },
                new L { speaker = "", mood = 0, text = "我睁开眼——天花板是陌生的，雕着看不懂的花纹。", voice = "voice_002" },
                new L { speaker = "", mood = 1, text = "这里是哪儿？我……又是谁？", voice = "voice_003" },
                new L { speaker = "", mood = 0, text = "屋子里站满了纸人。白的脸，红的唇，黑漆漆的眼洞，齐齐地朝着我。", voice = "voice_004" },
                new L { speaker = "", mood = 3, text = "床脚还躺着一具骷髅，骨头上缠着没烧干净的红纸。", voice = "voice_005" },
                new L { speaker = "", mood = 2, text = "它们是什么？为什么……我会和这些东西睡在一起？", voice = "voice_006" },
                new L { speaker = "", mood = 4, text = "……你终于，醒了。", voice = "voice_007" },
                new L { speaker = "", mood = 5, text = "香灰落下，像有人在黑暗里，轻轻叹了口气。", voice = "voice_008" },
            } },
            { "s11_1", new List<L> {
                new L { speaker = "", mood = 0, text = "心气涣散。手脚发软，耳边嗡嗡作响——「它」闻到了你的恐惧。", voice = "v_s11_1_01" },
                new L { speaker = "", mood = 0, text = "你太害怕了。「它」不再等你——它要追上来了！", voice = "v_s11_1_02" },
                new L { speaker = "", mood = 0, text = "香火聚气，心气缓缓回稳。", voice = "v_s11_1_03" },
                new L { speaker = "", mood = 0, text = "「它」认得你了。这一次，它要你更镇定。", voice = "v_s11_1_04" },
            } },
            { "s11_2", new List<L> {
                new L { speaker = "", mood = 0, text = "香已插入，时光于此刻定格。若身死，你将回到此香燃起之时、此室之中。", voice = "v_s11_2_01" },
                new L { speaker = "", mood = 0, text = "气散，形销。香火再塑形体——你回到了最近一次插香的时刻。", voice = "v_s11_2_02" },
            } },
            { "s11_3", new List<L> {
                new L { speaker = "", mood = 0, text = "逃！岔路在前——「它」在听你的脚步。", voice = "v_s11_3_01" },
                new L { speaker = "", mood = 0, text = "【抉择】向左，还是向右？（岔路越多，它越容易跟丢——但别回头。）", voice = "v_s11_3_02" },
                new L { speaker = "", mood = 0, text = "脚步声远了。「它」失去了你的踪迹——暂时。", voice = "v_s11_3_03" },
            } },
            { "s11_5", new List<L> {
                new L { speaker = "", mood = 0, text = "你自动举起了蜡烛。火光能照路——照不亮它。", voice = "v_s11_5_01" },
                new L { speaker = "", mood = 0, text = "【点燃蜡烛！】火光会逼退它——但只有一次。", voice = "v_s11_5_02" },
                new L { speaker = "", mood = 0, text = "蜡烛熄了。它再也不会畏惧这支烛火。（获得：来自纸灵的「红纸」）", voice = "v_s11_5_03" },
            } },
            { "s11_6", new List<L> {
                new L { speaker = "", mood = 0, text = "拾取：卧室开门钥匙（起始卧室）拾取：主厅箱子钥匙（厨房水缸）拾取：中堂钥匙（祠堂机关盒）拾取：蜡烛（主厅木盒）拾取：红纸（纸灵掉落，蜡烛驱赶后）拾取：钳子（书房）拾取：骷髅头（厨房火炉）拾取：毛笔（中堂）拾取：骨粉（枯井井桶）拾取：大门钥匙（结局二·画闭睛）", voice = "v_s11_6_01" },
            } },
            { "s1_1", new List<L> {
                new L { speaker = "", mood = 0, text = "头很沉。像在水底憋了很久的气，忽然被人捞上来。我睁开眼——天花板是陌生的，雕着看不懂的花纹。这里是哪儿？我……又是谁？", voice = "v_s1_1_01" },
                new L { speaker = "", mood = 0, text = "屋子里站满了纸人。白的脸，红的唇，黑漆漆的眼洞，齐齐地朝着我。床脚还躺着一具骷髅，骨头上缠着没烧干净的红纸。它们是什么？为什么……我会和这些东西睡在一起？", voice = "v_s1_1_02" },
                new L { speaker = "我", mood = 1, text = "镜子里的人，我认不出。她好像很害怕——可我明明还什么都没想起来。", voice = "v_s1_1_03" },
                new L { speaker = "", mood = 0, text = "【移动】使用方向键 / WASD 移动，鼠标或右摇杆转动视角。动作要轻。安静的地方，往往藏着不该惊动的东西。", voice = "v_s1_1_04" },
            } },
            { "s1_2", new List<L> {
                new L { speaker = "", mood = 0, text = "门是从外面锁上的。我试着推了推，纹丝不动。锁眼很小，像是特意配过一把细长的钥匙。", voice = "v_s1_2_01" },
                new L { speaker = "", mood = 0, text = "【提示】仔细观察房间里的每一样东西。纸人、骷髅、箱笼——线索不会自己开口说话。按住【E / 交互键】可以拾取和查看物品。", voice = "v_s1_2_02" },
                new L { speaker = "", mood = 0, text = "拾取：一炷香香身上刻着浅浅的字，像是有人用手指甲划上去的。", voice = "v_s1_2_03" },
                new L { speaker = "", mood = 0, text = "游戏的难度和表现将会与您的恐惧程度有关，如有能力，请尽量保持镇定。在燃起的香火附近，您的恐惧阈值将提高，若能多多收集，则更有大用。", voice = "v_s1_2_04" },
                new L { speaker = "我", mood = 1, text = "香……是谁给我留的？他好像算准了我会在这里醒来。", voice = "v_s1_2_05" },
            } },
            { "s2_1", new List<L> {
                new L { speaker = "", mood = 0, text = "这是房子的厅堂。迎面，一具尸体被双手横着吊在厅堂中央——整个人都用红纸贴着，脸的位置盖着一只纸人的面，针线沿着脸的轮廓密密缝死。它是谁？这里发生过什么？", voice = "v_s2_1_01" },
                new L { speaker = "我", mood = 1, text = "缝得好认真……好像有人怕这张脸掉下来。他在给谁收殓？还是在……藏什么？", voice = "v_s2_1_02" },
                new L { speaker = "", mood = 0, text = "香炉上插着三支香和一支红蜡烛。其中一支快要烧完了，另外两支静静地燃着，仿佛从来不会短下去。烛火是红色的——红得不正常。", voice = "v_s2_1_03" },
            } },
            { "s2_2", new List<L> {
                new L { speaker = "", mood = 0, text = "它来了。", voice = "v_s2_2_01" },
            } },
            { "s2_3", new List<L> {
                new L { speaker = "", mood = 0, text = "香火不能断，灵不会去燃着香火的地方。", voice = "v_s2_3_01" },
                new L { speaker = "", mood = 0, text = "已解锁指标：心气（理智值）现在，点燃你手中的香——把它插进香炉里。", voice = "v_s2_3_02" },
                new L { speaker = "", mood = 0, text = "灵以「气」为食。气者，心神也。人惧则气散，气散则灵壮。香火可助您聚气，若魂飞魄散，香火也可再塑形体。支一香可定灵，灵不敢进于内；立二香可壮心，灵不常近于身；矗三香则可驱灵，燃香方圆之地，灵不敢贸然靠近。然而灵有气盛之时，若您不慎激其嗔怒，则恐一香难御。", voice = "v_s2_3_03" },
            } },
            { "s2_4", new List<L> {
                new L { speaker = "", mood = 0, text = "一香：灵不敢进于此室。二香：灵不常近于身，出室一时辰内，遇灵之机大减。三香：香火护及四邻，灵不敢贸然靠近方圆之地。", voice = "v_s2_4_01" },
                new L { speaker = "", mood = 0, text = "香炉已满。若在别处插香，此处香火恐有熄灭之虞——请先斟酌。", voice = "v_s2_4_02" },
                new L { speaker = "", mood = 0, text = "此宅风水有定数，香火不可处处皆燃。若执意行此举，有房间的香将瞬间熄灭——其中不会有三香之室。", voice = "v_s2_4_03" },
            } },
            { "s2_5", new List<L> {
                new L { speaker = "", mood = 0, text = "大门上了锁，锁眼里还堵着什么东西。门缝、门框、门板——全被一种奇异的红纸封得严严实实。我试着撕、拽、划，纸纹丝不动，像长在门上的皮。", voice = "v_s2_5_01" },
                new L { speaker = "我", mood = 1, text = "撕不烂，也烧不动……这不是普通的纸。想出去，得先弄明白这宅子里到底藏了什么。", voice = "v_s2_5_02" },
                new L { speaker = "", mood = 0, text = "【目标更新】大门被红纸封死，常规手段无法破坏。深入宅院，寻找真相。", voice = "v_s2_5_03" },
            } },
            { "s2_6", new List<L> {
                new L { speaker = "", mood = 0, text = "一只旧木盒，锁得严严实实。锁身上刻着一个「主」字。", voice = "v_s2_6_01" },
                new L { speaker = "", mood = 0, text = "盒子锁着，需要一把钥匙。（提示：钥匙与「主厅」有关。）", voice = "v_s2_6_02" },
            } },
            { "s3_1", new List<L> {
                new L { speaker = "", mood = 0, text = "满架的书，落着灰。书桌上摊着一卷没写完的字，墨早已干透。这里像是有人常常读书写字的地方——只是很久没人来过了。", voice = "v_s3_1_01" },
                new L { speaker = "", mood = 0, text = "拾取：一炷香拾取：钳子", voice = "v_s3_1_02" },
            } },
            { "s3_2", new List<L> {
                new L { speaker = "", mood = 0, text = "第一页——「物灵」是由人创造的，载体是纸人。没有被「点睛」的纸人，是没有灵的。当纸人被点睛，就会从创造者身上吸取一些灵，创造出一个有灵气的「物灵」出来。载体为纸人的「物灵」，称为「纸灵」。纸灵会吸取人之气，纸人切忌「点睛」。", voice = "v_s3_2_01" },
                new L { speaker = "", mood = 0, text = "第二页——「纸灵」虽有心神，却逃不开畏火。赋予了「灵」的纸，将变得刀剪皆不断。", voice = "v_s3_2_02" },
                new L { speaker = "", mood = 0, text = "第三页——灵纸可以火燃，却不可烧尽。灵纸可吸收气恢复纸形，却需些时辰。彼时，「物灵」最为虚弱。", voice = "v_s3_2_03" },
                new L { speaker = "", mood = 0, text = "第四页——「纸灵」的「灵」不仅可来自人身，也可吸收于自然。当宅院风水邪魅，气的流通受阻时，最容易积攒邪恶之灵。恶灵可侵染物灵而夺其身。若宅院风水欠佳，务必让每个房间都香火常燃，以驱邪灵！", voice = "v_s3_2_04" },
                new L { speaker = "", mood = 0, text = "它没有点睛。", voice = "v_s3_2_05" },
                new L { speaker = "我", mood = 1, text = "没有点睛……那它是怎么活的？我忽然很想知道，这宅子里到底有没有——人。", voice = "v_s3_2_06" },
            } },
            { "s3_3", new List<L> {
                new L { speaker = "", mood = 0, text = "墙上画着一只竖着的瞳孔。它盯着我——不，它好像……在看着我身后。", voice = "v_s3_3_01" },
                new L { speaker = "我", mood = 1, text = "竖瞳……书里说「竖睛损气」。这宅子的主人，是在用眼睛做什么？", voice = "v_s3_3_02" },
            } },
            { "s4_1", new List<L> {
                new L { speaker = "", mood = 0, text = "供桌上一排排牌位，香灰积了厚厚一层。这里是祠堂——这家人把祖宗和亡魂，都供在同一个屋檐下。", voice = "v_s4_1_01" },
                new L { speaker = "", mood = 0, text = "拾取：一炷香拾取：残缺的祖籍", voice = "v_s4_1_02" },
            } },
            { "s4_2", new List<L> {
                new L { speaker = "", mood = 0, text = "近三代人的名字，密密地排着。最近一代只有两个名字——一个是男的，另一个……是我。可我根本不记得自己叫这个名字。", voice = "v_s4_2_01" },
                new L { speaker = "我", mood = 1, text = "那个名字……我见过。在哪见过？我到底是谁？为什么我会被写进他们家的族谱里？", voice = "v_s4_2_02" },
            } },
            { "s4_3", new List<L> {
                new L { speaker = "", mood = 0, text = "盒盖上嵌着四个瞳眼：右上、右下、左上、左下。瞳眼可以互换位置——像是要把某种「看」的顺序，重新摆对。", voice = "v_s4_3_01" },
                new L { speaker = "", mood = 0, text = "【机关】交换瞳眼的位置，令其排列如墙上的规矩。（错误组合：瞳眼转动，发出咔哒一声，随即归位）", voice = "v_s4_3_02" },
                new L { speaker = "", mood = 0, text = "机关打开了。里面是一把钥匙——钥匙上刻着「中堂」。", voice = "v_s4_3_03" },
            } },
            { "s4_4", new List<L> {
                new L { speaker = "", mood = 0, text = "墙上画着一只眼睛——没有瞳仁。眼眶里空荡荡的，像被谁挖走了什么。", voice = "v_s4_4_01" },
                new L { speaker = "我", mood = 1, text = "没有瞳……书里说「无睛无气」。它是在等谁，给它画上一只眼睛吗？", voice = "v_s4_4_02" },
            } },
            { "s5_1", new List<L> {
                new L { speaker = "", mood = 0, text = "灶冷灰白。灶台边堆着一大把烧得差不多的香，像是有人在这里一炷接一炷地烧了很久。墙角立着一口大水缸，水面黑沉沉的，看不出深浅。", voice = "v_s5_1_01" },
                new L { speaker = "", mood = 0, text = "拾取：香 ×2（从烧残的香中回收）", voice = "v_s5_1_02" },
            } },
            { "s5_2", new List<L> {
                new L { speaker = "", mood = 0, text = "水缸底沉着什么东西——泛着暗绿色的光。是一把生锈的铜钥匙，钥匙柄上刻着两个字：「主厅」。", voice = "v_s5_2_01" },
                new L { speaker = "", mood = 0, text = "拾取：生锈的铜钥匙（主厅）", voice = "v_s5_2_02" },
            } },
            { "s5_3", new List<L> {
                new L { speaker = "", mood = 0, text = "锅底刻着两个字，笔画深得像用刀剜出来的：「火炉」。", voice = "v_s5_3_01" },
                new L { speaker = "我", mood = 1, text = "火炉……炉子在哪儿？这口锅又是拿来煮什么的——我不太想知道答案。", voice = "v_s5_3_02" },
            } },
            { "s5_4", new List<L> {
                new L { speaker = "", mood = 0, text = "火炉里塞着什么白森森的东西。我用钳子一点点把它夹出来——是一个骷髅头，齿缝里塞着红纸的碎屑。", voice = "v_s5_4_01" },
                new L { speaker = "", mood = 0, text = "拾取：骷髅头", voice = "v_s5_4_02" },
            } },
            { "s5_5", new List<L> {
                new L { speaker = "", mood = 0, text = "墙上画着一只圆睁的眼睛，眼珠几乎撑满眼眶。", voice = "v_s5_5_01" },
                new L { speaker = "我", mood = 1, text = "圆睛夺气。书里的话，一句句都对上了。这宅子里的每一只眼睛，都在吸着什么东西。", voice = "v_s5_5_02" },
            } },
            { "s6_1", new List<L> {
                new L { speaker = "", mood = 0, text = "一口枯井，井壁干裂，井底堆着灰白的粉末，看不出是什么。井绳还在，桶挂在半空，晃晃悠悠。", voice = "v_s6_1_01" },
                new L { speaker = "", mood = 0, text = "拾取：一炷香", voice = "v_s6_1_02" },
            } },
            { "s6_2", new List<L> {
                new L { speaker = "", mood = 0, text = "骷髅头落进井底，在干裂的井壁上弹了两下——「咚——」巨响在井里来回撞荡，像有人敲了一记丧钟。", voice = "v_s6_2_01" },
                new L { speaker = "", mood = 0, text = "（警示：巨大的声响引来了「它」——纸灵正朝这个方向移动一次）", voice = "v_s6_2_02" },
                new L { speaker = "", mood = 0, text = "井绳自己动了。井桶一点一点升上来，桶里不是水——是骨粉。细细的、惨白的骨粉。骨粉中央压着一张纸条。", voice = "v_s6_2_03" },
                new L { speaker = "", mood = 0, text = "邪灵天生没有眼睛，它想要自己点睛。我不会让它得逞。", voice = "v_s6_2_04" },
                new L { speaker = "我", mood = 1, text = "「它」想要点睛……有人在阻止它。可那本书最后一页写的分明——它没有点睛。到底是谁……在替谁守这口井？", voice = "v_s6_2_05" },
            } },
            { "s7_1", new List<L> {
                new L { speaker = "", mood = 0, text = "这间屋子比别的都整洁，像有人日日收拾。床头摆着一本合上的日记，封皮磨得发亮。墙上挂着一只闭着的眼睛——眼皮画得格外安详，安详得瘆人。", voice = "v_s7_1_01" },
            } },
            { "s7_2", new List<L> {
                new L { speaker = "", mood = 0, text = "**三月二日：**先生说，只要让女孩给纸人点圆睛，她的灵就能尽数献给纸人，将纸人覆以男孩全身，再用香火作引，阴气锁阵，若成功，不稍几日，男孩的命便能还；若失败，则邪气侵染，男孩再也回不来。女儿，我对不起你，但是太太已经生不了了，我们家不能没有男孩。", voice = "v_s7_2_01" },
                new L { speaker = "", mood = 0, text = "**三月四日：**为什么？我明明照做了，为什么我的儿子依然没有活过来？还把我女儿的命也搭进去了，为什么为什么为什么为什么为什么？", voice = "v_s7_2_02" },
                new L { speaker = "", mood = 0, text = "**三月五日：**也许是贴的不够牢，我把儿子和纸人缝在一起了，为了家族未来，这一切是值得的。他一定还活着的，他一定会回来的。", voice = "v_s7_2_03" },
                new L { speaker = "", mood = 0, text = "**三月七日：**他们说它就是我的孩子。但我总感觉不一样，我感觉，它「不只」是我的孩子。我总听到半夜有声音。家里两天内就没了四只鸡。", voice = "v_s7_2_04" },
                new L { speaker = "", mood = 0, text = "**三月九日：**它杀了所有人。我没时间处理它了。是我毁了这一切。它把门锁住了，正合我意，我加了一层锁，谁也别想出去。中堂的钥匙我放在祠堂里。它不是我的孩子，我的儿子回不来了。我把女儿用纸人贴上，放到她的房间里。爸对不起你，现在家族破灭，男孩不男孩已经无所谓了，爸爸有罪，爸爸不配活，但你本来能好好活的。女儿，你等我，我来给纸人点睛了。", voice = "v_s7_2_05" },
                new L { speaker = "我", mood = 1, text = "那个女孩……是我。他缝的不是别人——是我。他亲手把我封进纸里。我……到底被缝了多久？", voice = "v_s7_2_06" },
            } },
            { "s7_3", new List<L> {
                new L { speaker = "", mood = 0, text = "第一页：以井为北，东南，西南，西北，东北各职一睛，以此为阵，后置以骨粉于中心处，四周盖以红纸，燃之，则能锁灵。红纸需取自纸灵，才可针对压制。切忌邪灵干扰，否则将招灵入宅！", voice = "v_s7_3_01" },
                new L { speaker = "", mood = 0, text = "第二页：竖睛损气，圆睛夺气，闭睛锁气，无睛无气。若要点睛，切记切记。", voice = "v_s7_3_02" },
                new L { speaker = "我", mood = 1, text = "锁灵之阵……骨粉、红纸、燃之。中堂。他要我在中堂，把这一切做完。", voice = "v_s7_3_03" },
            } },
            { "s7_4", new List<L> {
                new L { speaker = "", mood = 0, text = "墙上画着一只闭着的眼睛，睫毛根根分明。它闭着——可我知道，它在「看」。", voice = "v_s7_4_01" },
            } },
            { "s8_1", new List<L> {
                new L { speaker = "", mood = 0, text = "打开禁忌之门，将致纸灵嗔怒无常，是否开启？", voice = "v_s8_1_01" },
                new L { speaker = "", mood = 0, text = "门轴发出一声长长的呻吟。中堂庄严肃穆，数支蜡烛燃着红色的光晕，供案上的影子被拉得又长又斜。屋外，纸灵的怒哄声由远及近，像是它也知道，有什么东西被放出来了。", voice = "v_s8_1_02" },
                new L { speaker = "", mood = 0, text = "基态理智值永久下降一阶。", voice = "v_s8_1_03" },
            } },
            { "s8_2", new List<L> {
                new L { speaker = "", mood = 0, text = "房间中央，地面画着一个血色的符号——纹路繁复，像一只摊开的手，又像一只合拢的眼。这是仪式的准备。有人在等我把它做完。", voice = "v_s8_2_01" },
                new L { speaker = "", mood = 0, text = "拾取：毛笔拾取：一炷香（提示：中堂的香炉只能插一支香——此处香火，贵精不贵多。）", voice = "v_s8_2_02" },
            } },
            { "s8_3", new List<L> {
                new L { speaker = "", mood = 0, text = "好像还少了点东西。", voice = "v_s8_3_01" },
                new L { speaker = "", mood = 0, text = "骨粉、红纸、蜡烛、毛笔——都齐了。阵眼处，血色符号开始微微发烫。", voice = "v_s8_3_02" },
            } },
            { "s8_4", new List<L> {
                new L { speaker = "我", mood = 0, text = "（旁白）主角放好物品，准备用蜡烛点火时——屋外突然传来一声极近的吼叫。来不及了。她先扑过去关门，门闩刚刚落下，身后火苗已经舔上蜡烛。", voice = "v_s8_4_01" },
                new L { speaker = "我", mood = 0, text = "（旁白）纸灵在撞门。一下，两下——门板上的裂痕在扩大。仪式还没有进行完。", voice = "v_s8_4_02" },
                new L { speaker = "我", mood = 0, text = "「轰——」门碎了。纸灵闯进来，红纸翻涌如浪，房间摇摇欲坠。", voice = "v_s8_4_03" },
                new L { speaker = "我", mood = 0, text = "（旁白）纸灵抓住主角的脖子，把她整个人提起来。红纸缠上她的手腕，勒出细细的血痕。（对白·新增）纸灵喉咙里滚出半截人声，含糊得像隔着一层纸——「……还……我……」「……点睛……」", voice = "v_s8_4_04" },
                new L { speaker = "我", mood = 0, text = "（旁白）千钧一发之际，主角把手中的蜡烛掷向纸灵。火光在它身上炸开，它惨叫着在房间里东窜西窜。同一刻，仪式完成了——一道金色的锁从血色符号中腾起，牢牢锁住了纸灵。", voice = "v_s8_4_05" },
                new L { speaker = "我", mood = 0, text = "（旁白）主角捡起毛笔，一步步走到纸灵面前。正要下笔——纸灵一半的脸，流下了一行血色的眼泪。泪从纸人的眼眶里渗出来，顺着缝线，一滴一滴，落在她脚边。", voice = "v_s8_4_06" },
                new L { speaker = "", mood = 0, text = "选择：画圆睛 —— 让它得偿所愿选择：画闭睛 —— 让它彻底安息", voice = "v_s8_4_07" },
            } },
            { "剧情表_开场", new List<L> {
            } },
        };
    }
}
