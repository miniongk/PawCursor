using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class DesktopCat
{
    readonly Kitten kitten = new Kitten();
    Cat model;
    int density;
    bool lively = true;
    ToolStripMenuItem styleMenu;

    partial void ConfigureEdition()
    {
        coats = new[] { "黑猫", "橘猫", "白猫 · 灰色爱心", "三花", "美短 · 银虎斑", "狸花", "暹罗猫" };
        config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PawCursor", "options-independent.txt");
        if (test)
        {
            string mode = Environment.GetEnvironmentVariable("PAWCURSOR_TEST_STYLE");
            lively = string.Equals(mode, "lively", StringComparison.OrdinalIgnoreCase);
        }
    }

    partial void AddEditionMenu()
    {
        styleMenu = new ToolStripMenuItem("动画风格");
        string[] styles = { "经典复刻", "灵动增强" };
        for (int i = 0; i < styles.Length; i++)
        {
            int id = i;
            styleMenu.DropDownItems.Add(styles[i], null, delegate
            {
                lively = id == 1;
                Check(styleMenu, id);
                SaveOptions();
            });
        }
        menu.Items.Insert(1, styleMenu);
        Check(styleMenu, lively ? 1 : 0);

        showcase.DropDownItems.Add(new ToolStripSeparator());
        showcase.DropDownItems.Add("洗脸", null, delegate { demo = "wash"; });
        showcase.DropDownItems.Add("踩奶", null, delegate { demo = "knead"; });
    }

    partial void LoadEditionOptions(int[] values)
    {
        if (values.Length >= 5)
            lively = values[4] != 0;
        if (styleMenu != null)
            Check(styleMenu, lively ? 1 : 0);
    }

    partial void SaveEditionOptions(List<int> values)
    {
        values.Add(lively ? 1 : 0);
    }

    Task BeginRenderer()
    {
        return Task.FromResult(0);
    }

    void EndRenderer()
    {
        if (model != null)
        {
            model.Dispose();
            model = null;
        }
    }

    Task<Pose> Render(Input input)
    {
        float unit = scale * dpi;
        var frame = new FrameInput
        {
            time = input.time,
            dt = input.dt,
            x = input.pointer.X - area.X,
            y = input.pointer.Y - area.Y,
            width = area.Width,
            height = area.Height,
            unit = unit,
            press = input.press,
            scroll = input.scroll,
            volume = input.volume,
            grab = input.grab,
            busy = input.busy,
            reset = input.reset,
            demo = input.demo
        };

        kitten.Step(frame, lively);

        int need = unit > 1.85f ? 3 : 2;
        if (model == null || need != density)
        {
            if (model != null)
                model.Dispose();
            model = new Cat(need);
            density = need;
        }

        int ox = (int)Math.Round(kitten.x - side * .5);
        int oy = (int)Math.Round(kitten.y - side * .7);
        float drawX = (float)(kitten.x - ox);
        float drawY = (float)(kitten.y - oy);

        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.TranslateTransform(drawX, drawY);
            g.ScaleTransform(unit, unit);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            model.Draw(g, coat, kitten.pose, lively, input.time);
        }

        var pose = new Pose
        {
            origin = new Point(area.X + ox, area.Y + oy),
            state = kitten.state,
            hit = kitten.hit,
            voice = kitten.voice
        };

        if (kitten.ball)
        {
            V grip = model.Grip;
            pose.ball = new PointF(drawX + (float)(grip.x * unit), drawY + (float)((grip.y + 6) * unit));
        }

        if (test)
        {
            string dir = Environment.GetEnvironmentVariable("PAWCURSOR_TEST_FRAMES");
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                string trace = Path.Combine(dir, "trace.txt");
                string line = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0} {1} {2} {3}\r\n", count, ox, oy, pose.state);
                if (count == 0) File.WriteAllText(trace, line);
                else File.AppendAllText(trace, line);
            }
        }

        return Task.FromResult(pose);
    }
}
