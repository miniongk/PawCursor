using System;
using Pocket;

internal sealed class Words
{
    readonly int lang;
#if PAW_PACKS
    internal string AddPacks {get{return T("添加小伙伴…|新增小夥伴…|Add a companion…|仲間を追加…|친구 추가…");}}
    internal string MyPacks {get{return T("打开伙伴包文件夹|開啟夥伴包資料夾|Open companion folder|仲間フォルダーを開く|친구 폴더 열기");}}
    internal string PackAdded {get{return T("已添加小伙伴|已新增小夥伴|Companion added|仲間を追加しました|친구를 추가했어요");}}
    internal string PackBroken {get{return T("未能载入伙伴包。请检查版本和签名。|無法載入夥伴包，請檢查版本和簽章。|Check the companion pack version and signature.|パックの版と署名をご確認ください。|팩 버전과 서명을 확인하세요.");}}
    internal string PackWaiting {get{return T("保存或取消试搭后，伙伴包会自动加载。|儲存或取消試搭後會自動載入夥伴包。|Save or cancel your draft to load the new pack.|編集後にパックを読み込みます。|편집 완료 후 팩을 불러와요.");}}
#endif
    public Words(int langId){lang=langId;}
    string T(string text){return text.Split('|')[lang];}
    public string[] Split(string list){return T(list).Split('/');}
    public string FollowSpace {get{return T("跟随距离|跟隨距離|Following distance|ついてくる距離|따라오는 거리");}}
    public string FindSpace {get{return T("就近找空白  ·  实验功能|就近找空白  ·  實驗功能|Prefer clear areas nearby  ·  Experimental|近くの余白を探す  ·  試験機能|주변 빈 곳 찾기  ·  실험 기능");}}
    public string ShapeOnly {get{return T("仅按距离跟随，未读取屏幕颜色|僅依距離跟隨，未讀取螢幕顏色|Distance only · Screen sampling is off|距離のみ使用。画面の色は読み取りません|거리만 사용하며 화면 색을 읽지 않아요");}}
    public string ShapeHint {get{return T("只影响「智能陪伴」，鼠标靠近时仍可摸摸它|只影響「智慧陪伴」，滑鼠靠近時仍可摸摸牠|For Smart mode only. Move slowly to pet your companion.|おまかせモードで有効。ゆっくり近づくとなでられます|스마트 모드에서만 적용돼요. 천천히 다가가 쓰다듬어 보세요");}}
    public string SampleHint {get{return T("鼠标停稳后，读取附近一小块画面的颜色，每秒最多一次。|滑鼠停穩後，讀取附近一小塊畫面的顏色，每秒最多一次。|Samples the area around a still pointer at most once per second.|停止したポインタの周囲の色を毎秒最大1回読み取ります。|포인터가 멈추면 주변의 좁은 영역만 초당 최대 한 번 읽어요.");}}
    public string LocalHint {get{return T("只在本机分析颜色和边缘，不存图、不上传。|只在本機分析顏色和邊緣，不存圖、不上傳。|Colors and edges stay on this PC. No images saved or sent.|端末内で色や輪郭を判定し、画像を保存・送信しません。|이 기기에서만 색과 윤곽을 분석하며 이미지를 저장하거나 전송하지 않아요.");}}
    public string LimitHint {get{return T("遇到卡顿会自动降低频率，必要时只按距离跟随。|遇到延遲會自動降低頻率，必要時只依距離跟隨。|Slow samples trigger a cooldown. Distance tracking continues.|負荷が高いときは頻度を下げ、距離だけで追います。|부하가 크면 색상 확인 빈도를 줄이고 거리만 사용해요.");}}
    public string SampleFailed {get{return T("上次取色未成功，暂时按距离跟随|上次取色未成功，暫時依距離跟隨|Last sample unavailable · Using distance only|前回の読み取りに失敗。距離のみ使用します|마지막 확인에 실패해 잠시 거리만 사용해요");}}
    public string SampleReady {get{return T("已开启，回到桌面后等待鼠标停稳|已開啟，回到桌面後等待滑鼠停穩|Ready · Waiting for the pointer to settle on the desktop|オン · デスクトップでポインタの停止を待っています|켜짐 · 바탕 화면에서 포인터가 멈추기를 기다려요");}}
    public string SampleCount {get{return T("本次取色 {0} 次    上次 {1} ms|本次取色 {0} 次    上次 {1} ms|{0} samples this session    Last {1} ms|今回 {0} 回    直近 {1} ms|이번 세션 {0}회    최근 {1} ms");}}
    public string SampleCool {get{return T("已降频|已降頻|Cooling down|負荷軽減中|빈도 줄임");}}
    public string SampleIdle {get{return T("已待命，使用智能陪伴并关闭「减少动作」后生效|已待命，使用智慧陪伴並關閉「減少動作」後生效|Standing by · Use Smart mode with reduced motion off|待機中 · おまかせで動きの軽減をオフにすると有効|대기 중 · 스마트 모드에서 동작 줄이기를 꺼 주세요");}}
    public string[] Distances {get{return Split("近一点/适中/多留空间|近一點/適中/多留空間|Close/Medium/Extra space|近め/ふつう/広め|가까이/보통/넉넉하게");}}
    public string Mode {get{return T("陪伴方式|陪伴方式|Mode|モード|동행 모드");}}
    public string Smart {get{return T("智能陪伴|智慧陪伴|Smart|おまかせ|스마트");}}
    public string Classic {get{return T("经典跟随|經典跟隨|Classic|クラシック|클래식");}}
    public string ClassicTip {get{return T("贴着指针跑，转弯时绕步，停下来回头看你|貼著游標跑，轉彎時繞步，停下來回頭看你|Runs close, turns with you and looks up at rest|すぐそばを走り、止まるとこちらを向きます|가까이 따라오고 멈추면 고개를 돌려요");}}
    public string Guard {get{return T("防干扰|防干擾|Pointer|操作の保護|방해 방지");}}
    public string GuardHint {get{return T("仅用于经典跟随。可在「小伙伴」的跟随模式中切换。|僅用於經典跟隨。可在「小夥伴」的跟隨模式中切換。|For Classic only. Choose it in your companion’s follow menu.|クラシック専用。仲間の追従メニューで選択できます。|클래식 전용이에요. 친구의 따라가기 메뉴에서 선택하세요.");}}
    public string ClearTip {get{return T("始终让指针露在前面|一律讓游標顯示在前面|Keep the pointer in clear view|ポインタを隠さない|포인터가 가려지지 않게 하기");}}
    public string DragGuard {get{return T("拖选文字时暂停互动|拖選文字時暫停互動|Pause reactions during text selection|文字選択中は反応を休む|텍스트 선택 중 반응 멈추기");}}
    public string MarkTip {get{return T("在小伙伴前方标出点击落点|在小夥伴前方標出點擊位置|Show clicks in front of your companion|クリック位置を手前に表示|친구 앞에 클릭 지점 표시");}}
    public string TextRegion {get{return T("经过文字、调整窗口等精细操作时|經過文字、調整視窗等精細操作時|Over text, resize handles and precision tools|文字やウィンドウの境界に重なったとき|텍스트나 창 크기 조절 영역에서");}}
    public string[] TextChoices {get{return T("让开,继续跟随,暂时隐藏|讓開,繼續跟隨,暫時隱藏|Step aside,Stay close,Hide briefly|よける,追従を続ける,一時的に隠す|비켜서기,계속 따라가기,잠시 숨기기").Split(',');}}
    public string TextHint {get{return T("根据指针形状判断，不读取输入内容。|根據游標形狀判斷，不讀取輸入內容。|Uses the pointer shape. Never reads what you type.|ポインタの形で判定し、入力内容は読みません。|포인터 모양으로 구분하며 입력 내용은 읽지 않아요.");}}
    public string Play {get{return T("贴身互动|貼身互動|Playful|いっしょに遊ぶ|가까이 놀기");}}
    public string Park {get{return T("靠边休息|靠邊休息|Rest in place|指定位置で休む|자리 고정");}}
    public string SmartTip {get{return T("点按有回应，滚动翻一圈，拖选时等你|點按有回應，捲動翻一圈，拖選時等你|React to clicks, roll once per scroll and wait during drags|クリックに反応し、スクロールで一回転。ドラッグ中は待ちます|클릭에 반응하고 스크롤하면 한 번 굴러요. 드래그할 땐 기다려요");}}
    public string PlayTip {get{return T("跑步追上鼠标，点按和连续滚动都能互动|跑步追上滑鼠，點按和連續捲動都能互動|Chase the pointer and react to clicks and scrolling|ポインタの近くでクリックや連続スクロールに反応|포인터를 가까이 따라가며 클릭과 연속 스크롤에 반응해요");}}
    public string ParkTip {get{return T("留在选定位置，偶尔眨眼、打盹|留在選定位置，偶爾眨眼、打盹|Stay in place, blink and nap|指定した場所でまばたきやお昼寝|고른 자리에서 눈을 깜빡이고 낮잠을 자요");}}
    public string PinLater {get{return T("3 秒后取点|3 秒後取點|Pin in 3s|3 秒後に固定|3초 후 고정");}}
    public string TrySize {get{return T("试放 5 秒|試放 5 秒|Try for 5s|5 秒試す|5초 체험");}}
    public string Fitting {get{return T("桌面试放|桌面試放|Desktop preview|デスクトップで試す|바탕 화면 미리 보기");}}
    public string GoBack {get{return T("返回|返回|Back|戻る|돌아가기");}}
    public string TryHint {get{return T("试放期间保持安静，不会更改已选伙伴|試放時保持安靜，不會變更已選夥伴|A silent preview that keeps your current choice|音を出さず、今の設定のまま試せます|기존 설정을 바꾸지 않고 조용히 체험해요");}}
    public string PinHint {get{return T("把鼠标移到想停的位置，也可以直接按 F2|把滑鼠移到想停的位置，也可以直接按 F2|Move the pointer to a spot or press F2 there|移動先にポインタを合わせて F2 でも固定できます|원하는 위치로 옮기거나 그 위치에서 F2를 누르세요");}}
    public string Focus {get{return T("专注与快捷键|專注與快捷鍵|Focus & shortcuts|集中とショートカット|집중 및 단축키");}}
    public string Basics {get{return T("声音与通用|聲音與一般|Sound & general|サウンドと一般|소리 및 일반");}}
    public string StartupTitle {get{return T("开机自启|開機自動啟動|Start at sign-in|サインイン時に起動|로그인 시 시작");}}
    public string StartupHint {get{return T("登录 Windows 后只显示桌宠。|登入 Windows 後只顯示桌寵。|Only your desktop pet appears when you sign in.|ログイン後はデスクトップペットだけを表示します。|Windows에 로그인하면 데스크톱 펫만 표시돼요.");}}
    public string StartupUser {get{return T("仅当前用户|僅限目前使用者|Current user only|現在のユーザーのみ|현재 사용자만");}}
    public string StartupPath {get{return T("程序位置|程式位置|App location|アプリの場所|앱 위치");}}
    public string StartupLink {get{return T("启动快捷方式|啟動捷徑|Shortcut|ショートカット|바로 가기");}}
    public string StartupTarget {get{return T("原启动位置|原啟動位置|Previous path|以前の場所|이전 위치");}}
    public string StartupManage {get{return T("Windows 启动应用|Windows 啟動應用程式|Startup settings|スタートアップ設定|시작 앱 설정");}}
    public string StartupFolder {get{return T("打开启动文件夹|開啟啟動資料夾|Open Startup folder|フォルダーを開く|시작 폴더 열기");}}
    public string StartupRepair {get{return T("改用当前程序|改用目前程式|Use this copy|このアプリを使う|현재 앱 사용");}}
    public string StartupRemove {get{return T("移除快捷方式|移除捷徑|Remove shortcut|ショートカットを削除|바로 가기 삭제");}}
    public string StartupRefresh {get{return T("重新检查|重新檢查|Check again|再確認|다시 확인");}}
    public string StartupOn {get{return T("已添加|已加入|Added|追加済み|추가됨");}}
    public string StartupStopped {get{return T("系统已暂停|系統已暫停|Disabled in Windows|Windows で無効|Windows에서 사용 안 함");}}
    public string StartupMoved {get{return T("位置已变更|位置已變更|Location changed|場所が変わりました|위치 변경됨");}}
    public string StartupConflict {get{return T("同名项目|同名項目|Name in use|同名の項目あり|같은 이름 있음");}}
    public string StartupUnknown {get{return T("暂不可用|暫時無法使用|Unavailable|利用不可|사용 불가");}}
    public string StartupWillAdd {get{return T("开启后，PawCursor 会在你的启动文件夹中添加一个快捷方式。|開啟後，PawCursor 會在你的啟動資料夾中加入捷徑。|Turning this on adds a shortcut to your Windows Startup folder.|オンにすると、スタートアップフォルダーにショートカットを追加します。|켜면 Windows 시작 폴더에 바로 가기가 추가돼요.");}}
    public string StartupWillRemove {get{return T("卸载或删除程序前，请先关闭此开关，移除本版本的启动快捷方式。|解除安裝或刪除程式前，請先關閉此開關，移除此版本的啟動捷徑。|Turn this off to remove the shortcut before uninstalling or deleting the app.|アプリを削除する前に、ここでオフにしてショートカットを削除してください。|앱을 제거하거나 삭제하기 전에 이 설정을 꺼서 시작 바로 가기를 삭제하세요.");}}
    public string StartupSystemHint {get{return T("如果在任务管理器中禁用了此项，请前往「启动应用」重新开启。|若已在工作管理員停用此項，請前往「啟動應用程式」重新開啟。|If you disabled this in Task Manager, enable it in Startup settings.|タスク マネージャーで無効にした場合は、スタートアップ設定で有効にしてください。|작업 관리자에서 끈 경우 시작 앱 설정에서 다시 켜세요.");}}
    public string StartupPausedHint {get{return T("Windows 已禁用此项。要恢复自启，请在「启动应用」中开启。|Windows 已停用此項。若要恢復，請在「啟動應用程式」中開啟。|Windows disabled this item. Enable it in Startup settings to resume.|Windows で無効です。スタートアップ設定で有効にしてください。|Windows에서 꺼져 있어요. 시작 앱 설정에서 다시 켜세요.");}}
    public string StartupOldPaused {get{return T("Windows 已禁用原位置的启动项。你可以移除旧快捷方式。|Windows 已停用原位置的啟動項目。你可以移除舊捷徑。|Windows disabled the previous copy. You can remove its shortcut.|以前の場所での起動は無効です。古いショートカットを削除できます。|이전 위치의 시작 항목이 꺼져 있어요. 예전 바로 가기를 삭제할 수 있어요.");}}
    public string StartupMovedHint {get{return T("快捷方式指向其他位置。可选择改用当前程序，或移除原快捷方式。|捷徑指向其他位置。可改用目前的程式，或移除原捷徑。|The shortcut points elsewhere. Use this copy or remove the old shortcut.|以前の場所を参照しています。このアプリに変更するか、ショートカットを削除できます。|바로 가기가 다른 경로를 가리켜요. 현재 앱으로 바꾸거나 바로 가기를 삭제하세요.");}}
    public string StartupConflictHint {get{return T("启动文件夹已有同名项目，已保留原文件。请检查后再试。|啟動資料夾已有同名項目，已保留原檔案。請檢查後再試。|An item with that name already exists. Check your Startup folder.|同名の項目があるため変更しませんでした。フォルダーを確認してください。|시작 폴더에 같은 이름의 항목이 있어요. 기존 파일은 그대로 두었어요.");}}
    public string StartupFailed {get{return T("无法更新启动项。请检查启动文件夹和程序位置后重试。|無法更新啟動項目。請檢查啟動資料夾與程式位置後再試。|Could not update startup. Check the Startup folder and app location.|スタートアップを変更できません。フォルダーとアプリの場所を確認してください。|시작 항목을 변경하지 못했어요. 시작 폴더와 앱 위치를 확인하세요.");}}
    public string StartupChanged {get{return T("启动项有新变化，已刷新。请确认后再操作。|啟動項目有新變化，已重新整理。請確認後再操作。|The startup item changed elsewhere. Review it and try again.|別の場所で変更されました。内容を確認してもう一度お試しください。|시작 항목이 변경됐어요. 확인한 후 다시 시도하세요.");}}
    public string StartupOpenFailed {get{return T("无法打开，请在 Windows 设置中查看启动应用。|無法開啟，請在 Windows 設定中查看啟動應用程式。|Could not open it. Check Startup apps in Windows Settings.|開けません。Windows の設定でスタートアップを確認してください。|열 수 없어요. Windows 설정에서 시작 앱을 확인하세요.");}}
    public string Reduce {get{return T("减少动作，安静陪伴|減少動作，安靜陪伴|Reduce motion and quiet desktop reactions|動きを減らして静かに過ごす|움직임과 소리 줄이기");}}
    public string FrameRate {get{return T("桌面动画帧率上限|桌面動畫幀率上限|Desktop animation frame limit|デスクトップアニメの上限|데스크톱 애니메이션 프레임 제한");}}
    public string RateAutoHint {get{return T("正在自动调节，拖动滑条可手动限帧|正在自動調節，拖曳滑桿可手動限幀|Automatic · Drag to set a limit|自動調整中 · ドラッグして上限を設定|자동 조절 중 · 드래그하여 제한 설정");}}
    public string RateAuto {get{return T("自动|自動|Auto|自動|자동");}}
    public string RateHint {get{return T("较高帧率会增加 CPU 占用|較高幀率會增加 CPU 使用量|Higher rates use more CPU|高いほど CPU 負荷が増えます|높을수록 CPU 사용량이 늘어납니다");}}
    public string RateReduced {get{return T("减少动作时，实际帧率可能更低|減少動作時，實際幀率可能更低|Reduce motion may lower the actual rate|動きを減らすと実際のレートが下がります|움직임 줄이기 사용 시 실제 속도가 낮아질 수 있어요");}}
    public string Fullscreen {get{return T("全屏时自动收起|全螢幕時自動收起|Hide automatically in full screen|フルスクリーン時は自動で隠す|전체 화면에서 자동으로 숨기기");}}
    public string HotkeyOpen {get{return T("Alt + P  打开或收起控制台|Alt + P  開啟或收起控制台|Alt + P  Toggle Studio|Alt + P  パネルを開閉|Alt + P  설정 창 열기 및 닫기");}}
    public string Middle {get{return T("Alt + 鼠标中键  打开或收起控制台|Alt + 滑鼠中鍵  開啟或收起控制台|Alt + middle click  Toggle Studio|Alt + 中クリック  パネルを開閉|Alt + 가운데 클릭  설정 창 열기 및 닫기");}}
    public string PauseKey {get{return T("暂停或继续陪伴|暫停或繼續陪伴|Pause or resume|一時停止・再開|일시 정지 또는 계속");}}
    public string Off {get{return T("关闭|關閉|Off|オフ|끄기");}}
    public string AutoApply {get{return T("修改立即生效|變更立即生效|Changes apply immediately|変更はすぐに反映されます|변경 즉시 적용");}}
    public string TrySound {get{return T("试听|試聽|Test sound|試聴|소리 듣기");}}
    public string MutedAll {get{return T("已全部静音|已全部靜音|All muted|全体を消音|모두 음소거");}}
    public string SilentGroup {get{return T("本组静音|本組靜音|Group muted|この組は消音|그룹 음소거");}}
    public string WaitGroup {get{return T("选一个音量就能试听这一组伙伴|選擇音量就能試聽這組夥伴|Choose a volume to hear this group|音量を選ぶと、このグループの音を確認できます|이 그룹의 소리를 들으려면 볼륨을 선택하세요");}}
    public string WaitAll {get{return T("先取消全部静音，保留每组原来的音量|先取消全部靜音，保留各組原本音量|Unmute all to restore saved levels|全体の消音を解除すると元の音量に戻ります|전체 음소거를 해제하면 저장한 볼륨으로 돌아와요");}}
    public string WaitPause {get{return T("点右上角「继续」恢复桌面和声音|按右上角「繼續」恢復桌面和聲音|Resume at the top right to restore sound|右上の「再開」でサウンドを戻せます|오른쪽 위의 계속을 눌러 소리를 복원하세요");}}
    public string TrayTip {get{return T("右键托盘图标也能随时暂停或继续|右鍵點選托盤圖示也能隨時暫停或繼續|Right-click the tray icon to pause or resume|トレイの右クリックで一時停止・再開できます|트레이 아이콘을 우클릭해 일시 정지하거나 계속하세요");}}
    public string FitPaused {get{return T("继续陪伴后即可试放|繼續陪伴後即可試放|Resume before trying on desktop|再開後に試せます|바탕 화면 체험 전에 다시 시작하세요");}}
    public string ClosePanel {get{return T("收起控制台|收起控制台|Close Studio|パネルを閉じる|설정 창 닫기");}}
    public string[] Modes { get {return new[]{Smart,Scenes[1],Scenes[2],Scenes[3],Scenes[4],Scenes[5],Play,Classic};} }
    public string[] PauseKeys {get{return new[]{Off,"Alt + Shift + P","Ctrl + Alt + P"};}}
    public string Partners {get{return T("伙伴|夥伴|Partners|仲間|친구");}}
    public string Actions {get{return T("动作|動作|Actions|アクション|동작");}}
    public string Settings {get{return T("设置|設定|Settings|設定|설정");}}
    public string[] Families {get{return Split("猫咪与小熊猫/卜卜/五球/双宠|貓咪與小貓熊/卜卜/五球/雙寵|Cats & Panda/Bubu/Balls/Duo|猫とレッサーパンダ/ブブ/ボール/ペア|고양이와 레서판다/부부/다섯 공/듀오");}}
    public string[] Scenes {get{return Split("跟随/左上/右上/左下/右下/自由定位|跟隨/左上/右上/左下/右下/自由定位|Follow/Top left/Top right/Bottom left/Bottom right/Place freely|追従/左上/右上/左下/右下/自由配置|따라가기/왼쪽 위/오른쪽 위/왼쪽 아래/오른쪽 아래/직접 배치");}}
    public string[] Moves {get{return Split("弹跳/比心/翻滚/应援/波浪/打盹/哇卜卜/露齿/追逐/并排休息|彈跳/比心/翻滾/應援/波浪/打盹/哇卜卜/露齒/追逐/並排休息|Bounce/Hearts/Roll/Cheer/Wave/Nap/Star eyes/Grin/Chase/Settle|ジャンプ/ハート/ころがる/応援/ウェーブ/お昼寝/星の目/にっこり/追いかける/ひと休み|점프/하트/구르기/응원/웨이브/낮잠/별 눈/활짝 웃기/추격/휴식");}}
    public string[] Keys {get{return Split("左键/右键/中键/滚轮/静置/试表情/移动鼠标|左鍵/右鍵/中鍵/滾輪/靜置/試表情/移動滑鼠|Left click/Right click/Middle click/Wheel/Idle/Expression/Move mouse|左クリック/右クリック/中クリック/ホイール/待機/表情/マウス移動|왼쪽/오른쪽/가운데/휠/대기/표정/마우스 이동");}}
    public string Pointer {get{return T("指针|游標|Cursor|カーソル|포인터");}}
    public string Normal {get{return T("日常|日常|Normal|通常|기본");}}
    public string CatHint {get{return T("点击拍爪，绕着它画一圈，看看谁先晕|點擊拍爪，繞著牠畫一圈，看看誰先暈|Click to swat. Circle your pet to make it dizzy.|クリックで猫パンチ。周りを一周すると目が回るよ|클릭하면 앞발 톡! 한 바퀴 그리면 어질어질해요");}}
    public string Quick {get{return T("互动 0|互動 0|Play 0|遊び 0|놀이 0");}}
    public string Missing {get{return T("公仔资源无法读取，已保留猫咪模式|公仔資源無法讀取|Figure art unavailable · Cat mode|ネコのみ利用できます|캐릭터 파일 오류");}}
    public string OldHint {get{return T("旧版还在运行，可在顶部点按接管|舊版執行中，按上方切換|Use the top button to exit the old app.|上のボタンで旧版を終了|위에서 이전 앱을 닫으세요");}}
    public string AllFive {get{return T("五球同台|五球同台|All five|五人組|다섯 친구");}}
    public string Title {get{return T("选择造型|選擇造型|Choose a look|スタイル|모습 선택");}}
    public string Mouse {get{return T("鼠标互动|滑鼠互動|Mouse controls|操作|마우스 동작");}}
    public string ChaseHint {get{return T("把鼠标快速甩远再停下，它就会追上来飞扑|把滑鼠快速移遠再停下，牠就會追上來飛撲|Flick the pointer away and stop for a pounce.|ポインタを遠くへサッと動かして止めると飛びつくよ|포인터를 멀리 휙 움직였다 멈추면 달려와 뛰어올라요");}}
    public string Gestures {get{return T("专属动作|專屬動作|More moves|ポーズ|특별한 동작");}}
    public string SoundTip {get{return T("每组伙伴单独记忆音量。全部静音不会更改各组音量。|各組分別記住音量。全部靜音不會變更音量。|Each group keeps its own volume, even when muted.|各グループの音量はミュート中も記憶されます。|그룹별로 음량을 기억합니다.");}}
    public string HideError {get{return T("系统未能启用截图隐身|系統未能啟用截圖隱身|Capture exclusion unavailable|キャプチャ非表示は未対応です|캡처 숨김을 지원하지 않습니다");}}
    public string[] DuetNotes {get{return Split("卜卜弹跳，小猫轻拍/卜卜比心，小猫歪头/卜卜应援，小猫抬头/卜卜翻滚，小猫注视|卜卜彈跳，小貓拍爪/卜卜比心，小貓歪頭/卜卜應援，小貓抬頭/卜卜翻滾，小貓注視|Bounce and swat/Heart and head tilt/Cheer and look up/Roll and watch|ジャンプと猫パンチ/ハートと首かしげ/応援と見上げ/回転と見守り|점프와 앞발/하트와 갸웃/응원과 올려보기/구르기와 바라보기");}}
    public string Live {get{return T("桌面伙伴|桌面夥伴|On desktop|デスクトップ|데스크톱");}}
    public string Switch {get{return T("切回|切回|Back to|戻す|복귀");}}
#if PAW_CARD_LAB
    internal string FinishEdit {get{return T("请先完成或取消编辑|請先完成或取消編輯|Finish or cancel editing first|先に編集を完了またはキャンセル|편집을 완료하거나 취소하세요");}}
    internal string SaveForLater {get{return T("保存，旧版退出后生效|儲存，舊版結束後生效|Save for when the old app exits|保存（旧版の終了後に反映）|저장 · 이전 앱 종료 후 적용");}}
    internal string HideToTray {get{return lang==2?"Hide to tray":Close;}}
    internal string CloseAlbum {get{return T("请先关闭卡册|請先關閉卡冊|Close the album first|先にアルバムを閉じてください|앨범을 먼저 닫아 주세요");}}
#endif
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
    public string Display {get{return T("画面与性能|畫面與效能|Display & performance|表示とパフォーマンス|화면 및 성능");}}
    public string DisplayHint {get{return T("透明度、帧率、描边|透明度、幀率、描邊|Transparency, frame rate, outline|透明度、フレームレート、ふちどり|투명도, 프레임률, 윤곽선");}}
    public string SoundLanguage {get{return T("声音与语言|聲音與語言|Sound & language|サウンドと言語|소리 및 언어");}}
    public string FadeActive {get{return T("仅在操作鼠标时淡化|僅在操作滑鼠時淡化|Fade only while using the mouse|マウス操作中だけ半透明にする|마우스 사용 중에만 흐리게");}}
    public string FadeHint {get{return T("拖动滑条预览效果，0% 表示完全不透明。|拖曳滑桿預覽效果，0% 表示完全不透明。|Drag to preview. At 0% your companion is fully opaque.|ドラッグしてプレビュー。0% で完全に不透明です。|슬라이더로 미리 보세요. 0%는 완전히 불투명합니다.");}}
    public string FadeWait {get{return T("停止操作后恢复|停止操作後恢復|Restore after inactivity|操作を止めてから戻すまで|멈춘 후 원래대로");}}
    public string ReduceMotion {get{return T("减弱动态|減弱動態|Reduce motion|動きを減らす|동작 줄이기");}}
    public string PetFade {get{return T("伙伴透明度|夥伴透明度|Companion transparency|透明度|투명도");}}
    public string BodyOutline {get{return T("身体描边|身體描邊|Body outline|体のふちどり|몸 윤곽선");}}
    public string CatCursor {get{return T("猫咪和小熊猫都能玩指针玩具|貓咪和小貓熊都能玩游標玩具|Toys work with cats and the red panda.|おもちゃは猫とレッサーパンダ用です。|고양이와 레서판다 전용 장난감입니다.");}}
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
    public string Chirp {get{return T("啾一声|啾一聲|Chirp|キュッ|짹짹");}}
    public string TailHug {get{return T("抱抱尾巴|抱抱尾巴|Tail Hug|しっぽをぎゅっ|꼬리 안기");}}
    public string Name(Partner p)
    {
#if PAW_CARD_LAB
        if(p.Kind==0)return CardCloset.Name(p,Locale.Get(lang).Coats[p.Id]);
        if(p.Figure)return CardCloset.Name(p,local[lang][p.Id]);
#else
        if(p.Kind==0)return Locale.Get(lang).Coats[p.Id];
#endif
        return p.Duo?PairTitle:local[lang][p.Id];
    }
}
