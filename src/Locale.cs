using System;
using System.Globalization;

sealed class Locale
{
    public static readonly string[] NativeNames = { "简体中文", "繁體中文", "English", "日本語", "한국어" };
    public static readonly string[] ShortNames = { "简中", "繁中", "EN", "日本", "한국" };

    public string TrayText;
    public string CoatMenuShort, ActionMenuShort, YarnShort, PauseShort, ResumeShort;
    public string Quit, Timeout, Mute;
    public string[] Sizes, CoatShort, QuickActions;

    static readonly Locale[] All =
    {
        // 0: Simplified Chinese (zh-CN)
        new Locale
        {
            TrayText = "PawCursor · Alt+P 或单击打开轮盘，双击退出",
            CoatMenuShort = "花色",
            ActionMenuShort = "动作",
            YarnShort = "毛线球",
            PauseShort = "运行中",
            ResumeShort = "已暂停",
            Mute = "静音",
            Quit = "退出",
            Timeout = "启动超时",
            Sizes = new[] { "小号", "中号", "大号" },
            CoatShort = new[] { "黑猫", "橘猫", "灰心白", "三花", "银虎斑", "狸花", "暹罗" },
            QuickActions = new[] { "洗脸", "踩奶", "三连拍", "喵一声", "翻滚", "转圈", "跌倒", "睡觉" }
        },
        // 1: Traditional Chinese (zh-TW)
        new Locale
        {
            TrayText = "PawCursor · Alt+P 或單擊打開輪盤，雙擊退出",
            CoatMenuShort = "花色",
            ActionMenuShort = "動作",
            YarnShort = "毛線球",
            PauseShort = "執行中",
            ResumeShort = "已暫停",
            Mute = "靜音",
            Quit = "退出",
            Timeout = "啟動逾時",
            Sizes = new[] { "小號", "中號", "大號" },
            CoatShort = new[] { "黑貓", "橘貓", "灰心白", "三花", "銀虎斑", "狸花", "暹羅" },
            QuickActions = new[] { "洗臉", "踩奶", "三連拍", "喵一聲", "翻滾", "轉圈", "跌倒", "睡覺" }
        },
        // 2: English (en)
        new Locale
        {
            TrayText = "PawCursor · Alt+P or click wheel, double-click quit",
            CoatMenuShort = "Coat",
            ActionMenuShort = "Play",
            YarnShort = "Yarn",
            PauseShort = "Active",
            ResumeShort = "Paused",
            Mute = "Mute",
            Quit = "Quit",
            Timeout = "Startup timed out",
            Sizes = new[] { "Small", "Medium", "Large" },
            CoatShort = new[] { "Black", "Orange", "Heart", "Calico", "Silver", "Tabby", "Siamese" },
            QuickActions = new[] { "Wash", "Knead", "Swats", "Meow", "Roll", "Spin", "Fall", "Sleep" }
        },
        // 3: Japanese (ja)
        new Locale
        {
            TrayText = "PawCursor · Alt+P/クリックでメニュー、ダブルクリック終了",
            CoatMenuShort = "毛色",
            ActionMenuShort = "動き",
            YarnShort = "毛糸玉",
            PauseShort = "稼働中",
            ResumeShort = "停止中",
            Mute = "静音",
            Quit = "終了",
            Timeout = "起動がタイムアウトしました",
            Sizes = new[] { "小", "中", "大" },
            CoatShort = new[] { "黒猫", "茶トラ", "白猫", "三毛", "銀虎", "キジ", "シャム" },
            QuickActions = new[] { "顔洗い", "ふみ", "3連打", "にゃー", "ごろり", "回転", "転ぶ", "睡眠" }
        },
        // 4: Korean (ko)
        new Locale
        {
            TrayText = "PawCursor · Alt+P 또는 클릭 메뉴, 더블클릭 종료",
            CoatMenuShort = "털색",
            ActionMenuShort = "동작",
            YarnShort = "실타래",
            PauseShort = "실행 중",
            ResumeShort = "일시정지",
            Mute = "음소거",
            Quit = "종료",
            Timeout = "시작 시간 초과",
            Sizes = new[] { "작게", "보통", "크게" },
            CoatShort = new[] { "까망", "치즈", "하트백", "삼색", "실버", "고등어", "샴" },
            QuickActions = new[] { "세수", "꾹꾹이", "3연타", "야옹", "구르기", "회전", "꽈당", "잠자기" }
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

    public static void VerifyAll(int coatCount, int quickActionCount)
    {
        for (int i = 0; i < All.Length; i++)
        {
            Locale loc = All[i];
            if (String.IsNullOrEmpty(loc.TrayText) || loc.TrayText.Length > 63)
                throw new InvalidOperationException("Invalid tray text for locale " + i + " (len=" + (loc.TrayText == null ? 0 : loc.TrayText.Length) + ")");
            if (loc.CoatShort == null || loc.CoatShort.Length != coatCount)
                throw new InvalidOperationException("Coat label mismatch for locale " + i);
            if (loc.QuickActions == null || loc.QuickActions.Length != quickActionCount)
                throw new InvalidOperationException("Quick action label mismatch for locale " + i);
            if (loc.Sizes == null || loc.Sizes.Length != 3)
                throw new InvalidOperationException("Size label mismatch for locale " + i);
        }
    }
}
