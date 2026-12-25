using System;
using System.Globalization;

sealed class Locale
{
    public static readonly string[] NativeNames = { "简体中文", "繁體中文", "English", "日本語", "한국어" };

    public string TrayText;
    public string CoatMenu, SizeMenu, SoundMenu, YarnMenu, ShowcaseMenu, LanguageMenu;
    public string Pause, Resume, Quit, Timeout;
    public string Wash, Knead, DemoThreeSwats, Mute;
    public string[] Coats, Sizes, Actions;

    static readonly Locale[] All =
    {
        // 0: Simplified Chinese (zh-CN)
        new Locale
        {
            TrayText = "PawCursor  ·  右键设置，双击退出",
            CoatMenu = "切换花色",
            SizeMenu = "大小",
            SoundMenu = "音效音量",
            Mute = "静音",
            YarnMenu = "拖动时显示毛线球",
            ShowcaseMenu = "动作预览",
            Wash = "洗脸",
            Knead = "踩奶",
            DemoThreeSwats = "依次演示三种拍击",
            LanguageMenu = "语言 / Language",
            Pause = "暂停跟随",
            Resume = "继续跟随",
            Quit = "退出",
            Timeout = "启动超时",
            Coats = new[] { "黑猫", "橘猫", "白猫 · 灰色爱心", "三花", "美短 · 银虎斑", "狸花", "暹罗猫" },
            Sizes = new[] { "小号", "中号", "大号" },
            Actions = new[] { "待机", "散步", "奔跑", "左爪拍击", "右爪拍击", "双爪拍击", "抓毛线球", "加载中", "翻滚", "喵一声", "开心转圈", "转晕跌倒", "坐下", "趴下", "睡觉", "醒来" }
        },
        // 1: Traditional Chinese (zh-TW)
        new Locale
        {
            TrayText = "PawCursor  ·  右鍵設定，雙擊退出",
            CoatMenu = "切換花色",
            SizeMenu = "大小",
            SoundMenu = "音效音量",
            Mute = "靜音",
            YarnMenu = "拖動時顯示毛線球",
            ShowcaseMenu = "動作預覽",
            Wash = "洗臉",
            Knead = "踩奶",
            DemoThreeSwats = "依序示範三種拍擊",
            LanguageMenu = "語言 / Language",
            Pause = "暫停跟隨",
            Resume = "繼續跟隨",
            Quit = "退出",
            Timeout = "啟動逾時",
            Coats = new[] { "黑貓", "橘貓", "白貓 · 灰色愛心", "三花", "美短 · 銀虎斑", "狸花", "暹羅貓" },
            Sizes = new[] { "小號", "中號", "大號" },
            Actions = new[] { "待機", "散步", "奔跑", "左爪拍擊", "右爪拍擊", "雙爪拍擊", "抓毛線球", "載入中", "翻滾", "喵一聲", "開心轉圈", "轉暈跌倒", "坐下", "趴下", "睡覺", "醒來" }
        },
        // 2: English (en)
        new Locale
        {
            TrayText = "PawCursor · Right-click menu, double-click quit",
            CoatMenu = "Coat",
            SizeMenu = "Size",
            SoundMenu = "Volume",
            Mute = "Mute",
            YarnMenu = "Show yarn ball when dragging",
            ShowcaseMenu = "Actions",
            Wash = "Wash face",
            Knead = "Knead",
            DemoThreeSwats = "Demo all three swats",
            LanguageMenu = "Language",
            Pause = "Pause",
            Resume = "Resume",
            Quit = "Quit",
            Timeout = "Startup timed out",
            Coats = new[] { "Black Cat", "Orange Tabby", "White · Grey Heart", "Calico", "Silver Tabby", "Mackerel Tabby", "Siamese" },
            Sizes = new[] { "Small", "Medium", "Large" },
            Actions = new[] { "Idle", "Walk", "Run", "Left Paw Swat", "Right Paw Swat", "Both Paws Swat", "Yarn Stretch", "Loading", "Roll", "Meow", "Happy Spin", "Dizzy Fall", "Sit", "Lie Down", "Sleep", "Wake Up" }
        },
        // 3: Japanese (ja)
        new Locale
        {
            TrayText = "PawCursor · 右クリックで設定、ダブルクリックで終了",
            CoatMenu = "毛色",
            SizeMenu = "サイズ",
            SoundMenu = "音量",
            Mute = "ミュート",
            YarnMenu = "ドラッグ時に毛糸玉を表示",
            ShowcaseMenu = "アクション一覧",
            Wash = "顔洗い",
            Knead = "ふみふみ",
            DemoThreeSwats = "3種のパンチを連続再生",
            LanguageMenu = "言語 / Language",
            Pause = "一時停止",
            Resume = "再開",
            Quit = "終了",
            Timeout = "起動がタイムアウトしました",
            Coats = new[] { "黒猫", "茶トラ", "白猫・グレーハート", "三毛猫", "アメショ・シルバータビー", "キジトラ", "シャム猫" },
            Sizes = new[] { "小", "中", "大" },
            Actions = new[] { "待機", "歩く", "走る", "左パンチ", "右パンチ", "両手パンチ", "毛糸玉キャッチ", "読み込み中", "ごろりん", "にゃー", "ハッピー回転", "めまい転び", "おすわり", "ふせ", "おやすみ", "お目覚め" }
        },
        // 4: Korean (ko)
        new Locale
        {
            TrayText = "PawCursor · 우클릭 설정, 더블클릭 종료",
            CoatMenu = "털 색상",
            SizeMenu = "크기",
            SoundMenu = "음량",
            Mute = "음소거",
            YarnMenu = "드래그 시 실타래 표시",
            ShowcaseMenu = "동작 미리보기",
            Wash = "세수하기",
            Knead = "꾹꾹이",
            DemoThreeSwats = "세 가지 펀치 연속 시연",
            LanguageMenu = "언어 / Language",
            Pause = "일시정지",
            Resume = "다시 시작",
            Quit = "종료",
            Timeout = "시작 시간 초과",
            Coats = new[] { "검은 고양이", "치즈 태비", "하얀 고양이 · 회색 하트", "삼색 고양이", "실버 태비", "고등어 태비", "샴 고양이" },
            Sizes = new[] { "작게", "보통", "크게" },
            Actions = new[] { "대기", "걷기", "달리기", "왼발 펀치", "오른발 펀치", "양발 펀치", "실타래 잡기", "로딩 중", "구르기", "야옹", "신난 회전", "어질 꽈당", "앉기", "엎드리기", "잠자기", "기상" }
        }
    };

    public static int Count { get { return All.Length; } }

    public static Locale Get(int id)
    {
        return All[id >= 0 && id < All.Length ? id : 0];
    }

    public static int Detect()
    {
        CultureInfo ui = CultureInfo.CurrentUICulture;
        string name = ui.Name;
        string two = ui.TwoLetterISOLanguageName;
        if (String.Equals(two, "zh", StringComparison.OrdinalIgnoreCase))
        {
            if (name.IndexOf("Hant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("TW", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("HK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("MO", StringComparison.OrdinalIgnoreCase) >= 0)
                return 1;
            return 0;
        }
        if (String.Equals(two, "ja", StringComparison.OrdinalIgnoreCase)) return 3;
        if (String.Equals(two, "ko", StringComparison.OrdinalIgnoreCase)) return 4;
        return 2;
    }

    public static void VerifyAll(int coatCount, int actionCount)
    {
        for (int i = 0; i < All.Length; i++)
        {
            Locale loc = All[i];
            if (String.IsNullOrEmpty(loc.TrayText) || loc.TrayText.Length > 63)
                throw new InvalidOperationException("Invalid tray text for locale " + i);
            if (loc.Coats == null || loc.Coats.Length != coatCount)
                throw new InvalidOperationException("Coat label mismatch for locale " + i);
            if (loc.Actions == null || loc.Actions.Length != actionCount)
                throw new InvalidOperationException("Action label mismatch for locale " + i);
            if (loc.Sizes == null || loc.Sizes.Length != 3)
                throw new InvalidOperationException("Size label mismatch for locale " + i);
        }
    }
}
