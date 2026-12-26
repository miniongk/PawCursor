using System;
using Pocket;

internal sealed class Words
{
    readonly int lang;
    public Words(int langId){lang=langId;}
    string T(string text){return text.Split('|')[lang];}
    public string[] Split(string list){return T(list).Split('/');}
    public string Partners {get{return T("伙伴|夥伴|Partners|仲間|친구");}}
    public string Actions {get{return T("动作|動作|Actions|アクション|동작");}}
    public string Settings {get{return T("设置|設定|Settings|設定|설정");}}
    public string[] Families {get{return Split("小猫/卜卜/五球/双宠|小貓/卜卜/五球/雙寵|Cats/Bubu/Balls/Duo|ネコ/ブブ/ボール/ペア|고양이/부부/다섯 공/듀오");}}
    public string[] Scenes {get{return Split("跟随/左上/右上/左下/右下/自由定位|跟隨/左上/右上/左下/右下/自由定位|Follow/Top left/Top right/Bottom left/Bottom right/Place freely|追従/左上/右上/左下/右下/自由配置|따라가기/왼쪽 위/오른쪽 위/왼쪽 아래/오른쪽 아래/직접 배치");}}
    public string[] Moves {get{return Split("弹跳/比心/翻滚/应援/波浪/打盹/哇卜卜/露齿/追逐/并排休息|彈跳/比心/翻滾/應援/波浪/打盹/哇卜卜/露齒/追逐/並排休息|Bounce/Hearts/Roll/Cheer/Wave/Nap/Star eyes/Grin/Chase/Settle|ジャンプ/ハート/ころがる/応援/ウェーブ/お昼寝/星の目/にっこり/追いかける/ひと休み|점프/하트/구르기/응원/웨이브/낮잠/별 눈/활짝 웃기/추격/휴식");}}
    public string[] Keys {get{return Split("左键/右键/中键/滚轮/静置/试表情/移动鼠标|左鍵/右鍵/中鍵/滾輪/靜置/試表情/移動滑鼠|Left click/Right click/Middle click/Wheel/Idle/Expression/Move mouse|左クリック/右クリック/中クリック/ホイール/待機/表情/マウス移動|왼쪽/오른쪽/가운데/휠/대기/표정/마우스 이동");}}
    public string Pointer {get{return T("指针|游標|Cursor|カーソル|포인터");}}
    public string Normal {get{return T("日常|日常|Normal|通常|기본");}}
    public string CatHint {get{return T("在这里点左键、右键或中键，试试拍爪|點左鍵、右鍵或中鍵，試試拍爪|Try a left, right or middle click for a swat.|左右と中クリックで猫パンチ|왼쪽, 오른쪽, 가운데 클릭으로 앞발 톡");}}
    public string Quick {get{return T("互动 0|互動 0|Play 0|遊び 0|놀이 0");}}
    public string Missing {get{return T("公仔资源无法读取，已保留猫咪模式|公仔資源無法讀取|Figure art unavailable · Cat mode|ネコのみ利用できます|캐릭터 파일 오류");}}
    public string OldHint {get{return T("旧版还在运行，可在顶部点按接管|舊版執行中，按上方切換|Use the top button to exit the old app.|上のボタンで旧版を終了|위에서 이전 앱을 닫으세요");}}
    public string AllFive {get{return T("五球同台|五球同台|All five|五人組|다섯 친구");}}
    public string Title {get{return T("选择造型|選擇造型|Choose a look|スタイル|모습 선택");}}
    public string Mouse {get{return T("鼠标互动|滑鼠互動|Mouse controls|操作|마우스 동작");}}
    public string Gestures {get{return T("专属动作|專屬動作|More moves|ポーズ|특별한 동작");}}
    public string SoundTip {get{return T("每组伙伴单独记忆音量。全部静音不会更改各组音量。|各組分別記住音量。全部靜音不會變更音量。|Each group keeps its own volume, even when muted.|各グループの音量はミュート中も記憶されます。|그룹별로 음량을 기억합니다.");}}
    public string HideError {get{return T("系统未能启用截图隐身|系統未能啟用截圖隱身|Capture exclusion unavailable|キャプチャ非表示は未対応です|캡처 숨김을 지원하지 않습니다");}}
    public string[] DuetNotes {get{return Split("卜卜弹跳，小猫轻拍/卜卜比心，小猫歪头/卜卜应援，小猫抬头/卜卜翻滚，小猫注视|卜卜彈跳，小貓拍爪/卜卜比心，小貓歪頭/卜卜應援，小貓抬頭/卜卜翻滾，小貓注視|Bounce and swat/Heart and head tilt/Cheer and look up/Roll and watch|ジャンプと猫パンチ/ハートと首かしげ/応援と見上げ/回転と見守り|점프와 앞발/하트와 갸웃/응원과 올려보기/구르기와 바라보기");}}
    public string Live {get{return T("桌面伙伴|桌面夥伴|On desktop|デスクトップ|데스크톱");}}
    public string Switch {get{return T("切回|切回|Back to|戻す|복귀");}}
    public string Preview {get{return T("互动预览|互動預覽|Live preview|プレビュー|미리보기");}}
    public string Select {get{return T("换到桌面|換到桌面|Use on desktop|デスクトップに適用|데스크톱에 적용");}}
    public string Close {get{return T("收起到托盘|收起到系統匣|Show desktop|トレイにしまう|트레이로 숨기기");}}
    public string Label {get{return T("体型|體型|Size|サイズ|크기");}}
    public string Place {get{return T("位置|位置|Position|配置|위치");}}
    public string Fixed {get{return T("固定|固定|Pin|固定|고정");}}
    public string PositionTip {get{return T("选好角落，或把鼠标移到目标位置按 F2。|選好角落，或把滑鼠移到目標位置按 F2。|Pick a corner or point anywhere and press F2.|四隅を選ぶか、置きたい位置で F2 を押します。|모서리를 선택하거나 원하는 곳에서 F2를 누르세요.");}}
    public string Applied {get{return T("收起后继续陪伴|收起後繼續陪伴|Resumes when closed|閉じると再開|창을 닫으면 다시 시작");}}
    public string Pending {get{return T("试选中 · 桌面未更换|試選中 · 桌面未更換|Preview only|お試し中|미리보는 중");}}
    public string Pause {get{return T("暂停|暫停|Pause|一時停止|일시정지");}}
    public string Resume {get{return T("继续|繼續|Resume|再開|재개");}}
    public string Paused {get{return T("桌面已暂停|桌面已暫停|Desktop paused|一時停止中|일시정지 중");}}
    public string Audio {get{return T("伙伴音量|夥伴音量|Partner volume|音量|친구 음량");}}
    public string MuteAll {get{return T("全部静音|全部靜音|Mute all|すべて消音|전체 음소거");}}
    public string SoundOn {get{return T("恢复声音|恢復聲音|Unmute|消音を解除|음소거 해제");}}
    public string Privacy {get{return T("截图 / 录屏时隐藏伙伴|截圖或錄影時隱藏夥伴|Hide companions in screen captures|キャプチャから隠す|화면 캡처 시 숨기기");}}
    public string CatCursor {get{return T("仅小猫使用逗猫指针 · 其他伙伴保留系统指针|僅小貓使用逗貓游標 · 其他夥伴保留系統游標|Toy cursors apply to cats only.|おもちゃカーソルはネコ専用です。|장난감 커서는 고양이 전용입니다.");}}
    public string Help {get{return T("左键弹跳 · 右键比心 · 滚轮翻滚|左鍵彈跳 · 右鍵比心 · 滾輪翻滾|Left to bounce · Right for hearts · Scroll to roll|左でジャンプ・右でハート・ホイールで回転|왼쪽 점프 · 오른쪽 하트 · 휠 구르기");}}
    public string PairTitle {get{return T("暹罗猫 × 经典橙卜|暹羅貓 × 經典橙卜|Siamese × Bubu|シャム × ブブ|샴 × 부부");}}
    public string PairInfo {get{return T("卜卜先跳，小猫再追|卜卜先跳，小貓再追|Bubu hops, the kitten follows|ブブを追いかけるネコ|부부를 따라가는 고양이");}}
    public string PairClose {get{return T("停稳了再坐下，折返时从猫咪头顶跃过。|停穩再坐下，折返時躍過貓咪。|A gentle stop, then a hop over the kitten.|止まって座り、折り返しでジャンプ。|멈춰서 앉고 돌아설 때 뛰어넘어요.");}}
    public string PairTip {get{return T("在舞台上左右移动鼠标，或点「追逐」试试。|在舞台上左右移動滑鼠，或按「追逐」試試。|Move across the stage or try Chase.|舞台でマウスを動かしてみよう。|미리보기 안에서 포인터를 움직여 보세요.");}}
    public string GroupTip {get{return T("中键让五球朝鼠标方向接力起跳|中鍵讓五球朝滑鼠方向接力起跳|Middle click for a wave toward the pointer|中クリックでウェーブ|가운데 클릭으로 웨이브");}}
    public string StageOnly {get{return T("面板打开时，互动和音效只在左侧预览。|面板開啟時，互動和音效只在左側預覽。|Only the preview reacts while Studio is open.|パネル表示中はプレビューのみ反応します。|창이 열리면 미리보기만 반응합니다.");}}
    public string LostKey {get{return T("快捷键被占用 · 请从托盘打开|快速鍵被佔用 · 請從系統匣開啟|Hotkey busy · Use tray|トレイから開く|트레이에서 열기");}}
    public string SaveError {get{return T("设置未能保存|設定未能儲存|Could not save settings|保存に失敗|저장 실패");}}
    public string OldLive {get{return T("旧版运行中 · 退出旧版后接管|舊版執行中 · 結束後接管|Legacy app active · switch over|旧版を終了して切替|기존 앱 닫고 전환");}}
    public string Show {get{return T("打开控制台|開啟控制台|Open Studio|パネルを開く|스튜디오 열기");}}
    public string HotkeyHint {get{return T("Alt + P 打开控制台，Esc 收起。右击托盘图标可切回上一位伙伴。|Alt + P 開啟，Esc 收起。右擊系統匣圖示可切回上一位夥伴。|Alt + P opens Studio. Esc hides it. Right-click the tray icon to switch back.|Alt + P で開く、Esc で閉じる。トレイから前の仲間に戻せます。|Alt + P로 열고 Esc로 닫습니다. 트레이에서 이전 친구로 전환할 수 있어요.");}}
    static readonly string[][] local={
        Shelf.Labels,
        "經典橙卜/倔強藍卜/哇卜卜/露齒橙卜/K 歌之卜/約翰藍龍/丘比粉龍/蜜蜂/太空/福氣滿滿/熊貓/醒獅/馴鹿/聖誕老人/薑餅/聖誕樹/雪人/派對帽/紳士禮帽/棒球帽/慶生蛋糕/皇冠橙卜/倔強蛋糕/純真擁抱/糖葫蘆/獸球/冠球/信球/瑪球/石球/五球怪/5555/藍恐龍/棕恐龍/棒棒棒球/菠蘿油/知足球/馬不停蹄/白馬王子/聖誕夜驚魂/五球同台".Split('/'),
        "Bubu/Blue Bubu/Wow/Grin/Karaoke/Blue Dino/Pink Dino/Bee/Space/Lucky/Panda/Lion/Reindeer/Santa/Gingerbread/Tree/Snowman/Party/Top hat/Cap/Birthday/Crown/Blue cake/Hug/Candy/Monster/Guan/Ashin/Masa/Stone/Monster/5555/Blue Dino/Brown Dino/Baseball/Bun/Football/Pony/Prince/Halloween/All five".Split('/'),
        "オレンジ/ブルー/星の目/笑顔/カラオケ/青い竜/ピンクの竜/ミツバチ/宇宙/福/パンダ/獅子舞/トナカイ/サンタ/ジンジャー/ツリー/雪だるま/パーティー/シルク帽/キャップ/誕生日/王冠/青いケーキ/ハグ/フルーツ/モンスター/グァン/シン/マサ/ストーン/怪獣/5555/青い恐竜/茶色の恐竜/野球/パン/サッカー/馬/王子/ハロウィン/五人組".Split('/'),
        "주황 부부/파랑 부부/별 눈/웃음/노래방/파란 용/분홍 용/꿀벌/우주/행운/판다/사자/순록/산타/진저브레드/트리/눈사람/파티/신사 모자/야구 모자/생일/왕관/파란 케이크/포옹/탕후루/비스트/관/신/마사/스톤/몬스터/5555/파란 공룡/갈색 공룡/야구/빵/축구/조랑말/왕자/핼러윈/다섯 친구".Split('/')
    };
    public string Name(Partner p)
    {
        if(p.Kind==0)return Locale.Get(lang).Coats[p.Id];
        return p.Duo?PairTitle:local[lang][p.Id];
    }
}
