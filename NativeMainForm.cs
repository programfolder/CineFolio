using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Windows.Forms.VisualStyles;

namespace MovieManager;

/// <summary>原生 WinForms 主界面：启动即显示列表，不初始化 WebView2 内核。</summary>
public partial class NativeMainForm : Form
{
    private static readonly string BinDir = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly string ProgramDir = FindProgramDir(BinDir);
    private static readonly string DataDir = Path.Combine(ProgramDir, "data");
    private static readonly string MoviesFile = Path.Combine(BinDir, "movies.json");   // 运行时数据：与 exe 同目录（data\ 那份仅用于梳理基础数据）
    private static readonly string ConfigFile = Path.Combine(ProgramDir, "config.json");
    private static readonly string HistoryFile = Path.Combine(BinDir, "play_history.json");   // 播放历史：与 exe 同目录，独立于 movies.json

    private static readonly string[] GENRES = { "动作", "犯罪", "战争", "科幻", "惊悚", "悬疑", "剧情", "奇幻", "喜剧", "爱情", "恐怖", "传记", "历史", "纪录", "剧集", "儿童片" };
    private static readonly string[] REGIONS = { "印度电影", "国产电影", "欧美电影", "日韩电影" };

    // 分类 -> 图标文件名（wwwroot/icons/png/*.png）
    private static readonly Dictionary<string, string> CAT_ICON = new()
    {
        ["__all"] = "all", ["__fav"] = "fav", ["__uncat"] = "uncat",
        ["喜剧"] = "comedy", ["动作"] = "action", ["爱情"] = "romance", ["科幻"] = "scifi",
        ["奇幻"] = "fantasy", ["悬疑"] = "mystery", ["恐怖"] = "horror", ["战争"] = "war",
        ["犯罪"] = "thriller", ["惊悚"] = "thriller", ["剧情"] = "drama", ["传记"] = "biography",
        ["历史"] = "history", ["纪录"] = "documentary",
        ["儿童片"] = "fantasy", ["剧集"] = "drama",
        ["印度电影"] = "india", ["国产电影"] = "china", ["欧美电影"] = "europe", ["日韩电影"] = "all"
    };
    private static string IconPath(string cat) => Path.Combine(WebRoot, "icons", "png", (CAT_ICON.TryGetValue(cat, out var f) ? f : "all") + ".png");

    // 关键词推断词典（与 WebView 版 app.js 一致）：扩充英文类型词与常见 IP/系列名；历史类去掉单字误伤
    private static readonly Dictionary<string, string[]> GENRE_KW = new()
    {
        ["喜剧"] = new[]{"喜剧","搞笑","爆笑","大话","疯狂","囧","开心","脱口","小品","相声","欢乐","恶搞","喜剧片","comedy","funny","大话西游","功夫足球","国产凌凌漆","喜剧之王"},
        ["动作"] = new[]{"动作","拳","功夫","武打","武侠","枪战","刺杀","谍","速度与激情","碟中谍","007","变形金刚","特种兵","反恐","格斗","杀手","追击","action","拳击","暴力","猎杀","铁血","敢死","火线","爆破"},
        ["爱情"] = new[]{"爱情","恋爱","恋人","爱人","情书","初恋","约会","婚姻","婚礼","浪漫","心动","爱恋","love","romance","romantic","爱情片","恋恋","情缘","真爱"},
        ["科幻"] = new[]{"科幻","星球","星际","太空","机器人","人工智能","未来","异形","黑客帝国","星球大战","星际迷航","时间机器","火星","变异","超能力","赛博","scifi","sci-fi","机械公敌","银翼杀手","终结者","侏罗纪","哥斯拉","环太平洋","明日边缘","月球","源代码","黑洞"},
        ["奇幻"] = new[]{"奇幻","魔法","哈利波特","指环王","魔戒","童话","神话","精灵","龙","纳尼亚","冰雪","灰姑娘","阿拉丁","怪物","神兽","fantasy","加勒比海盗","冰雪奇缘","权力的游戏","木乃伊"},
        ["悬疑"] = new[]{"悬疑","推理","侦探","福尔摩斯","柯南","谜","失踪","密室","谋杀","破案","疑云","真凶","反转","烧脑","mystery","禁闭岛","七宗罪","盗梦空间","看不见的客人","记忆碎片","致命魔术"},
        ["恐怖"] = new[]{"恐怖","惊魂","咒","鬼","僵尸","丧尸","招魂","午夜","凶","怨","异度","猛鬼","驱魔","horror","恐怖片","电锯惊魂","贞子","昆池岩"},
        ["战争"] = new[]{"战争","战场","士兵","部队","诺曼底","拯救大兵","二战","战役","军队","空战","海战","战俘","war","敦刻尔克","血战钢锯岭","长津湖","坦克","上甘岭"},
        ["犯罪"] = new[]{"犯罪","罪案","凶杀","谋杀","杀人","黑帮","警匪","劫案","抢劫","盗窃","诈骗","绑架","毒贩","缉毒","追凶","反黑","罪犯","越狱","crime","教父","无间道","盗火线","好家伙"},
        ["惊悚"] = new[]{"惊悚","追杀","逃亡","生死","狙击","暗杀","极限","危机","惊爆","谍影","谍战","威胁","连环","thriller","惊悚片","保持缄默"},
        ["剧情"] = new[]{"剧情","人生","岁月","守望","活着","平凡","温情","成长","亲情","励志","梦想","告别","时光","drama","剧情片","阿甘正传","肖申克","绿里奇迹"},
        ["传记"] = new[]{"传记","自传","传奇","乔布斯","拳王","国王","女王","总统","人物志","biography","传记片"},
        ["历史"] = new[]{"历史","王朝","帝国","古代","三国","秦始皇","宫廷","史诗","history","历史片","大唐","大宋","大明","大清","唐朝","宋朝","明朝","清朝","罗马","埃及","金字塔"},
        ["纪录"] = new[]{"纪录","纪录片","探索","国家地理","bbc","cctv","自然","宇宙","地球","动物世界","世界遗产","人文","发现","documentary","nature"},
        ["儿童片"] = new[]{"儿童","少儿","动画","卡通","动漫","亲子","童话","宝宝","小孩","迪士尼","皮克斯","宫崎骏","children","儿童片","哆啦a梦","芭比","海绵宝宝","小猪佩奇","汪汪队","天线宝宝","喜羊羊","熊出没","猫和老鼠","蜡笔小新"},
        ["剧集"] = new[]{"剧集","连续剧"," tv ","第1季","第2季","第3季","第一季","第二季","第三季","season","全1集","全10集","全20集","episode"}
    };
    private static readonly Dictionary<string, string[]> REGION_KW = new()
    {
        ["印度电影"] = new[]{"印度","bollywood","宝莱坞","印地","indian","印度语"},
        ["国产电影"] = new[]{"国粤","国语","国产","华语","中字","内地","大陆","港片","台片","粤语"},
        ["欧美电影"] = new[]{"欧美","欧洲","美国","好莱坞","英语","法语","德语","意大利","西班牙","英剧","法剧","德剧","俄语","美剧"},
        ["日韩电影"] = new[]{"日本","韩国","日剧","韩剧","日语","韩语","日影","韩影","japan","japanese","korea","korean"}
    };

    private static List<string> InferCats(JsonObject m)
    {
        var hay = string.Join(" ", S(m, "title"), S(m, "title_en"), S(m, "file_name"),
            string.Join(" ", m["aliases"] is JsonArray al ? al.Select(x => x?.GetValue<string>() ?? "") : Array.Empty<string>())).ToLowerInvariant();
        var outList = new List<string>();
        foreach (var (g, words) in GENRE_KW) if (words.Any(w => hay.Contains(w.ToLowerInvariant()))) outList.Add(g);
        foreach (var (r, words) in REGION_KW) if (words.Any(w => hay.Contains(w.ToLowerInvariant()))) outList.Add(r);
        // S01E01 / 1x01 等剧集编号特征，补关键词覆盖不到的分集影片
        if (System.Text.RegularExpressions.Regex.IsMatch(hay, @"\bs?\d{1,2}e\d{1,2}\b|\b\d{1,2}x\d{2}\b") && !outList.Contains("剧集")) outList.Add("剧集");
        return outList.Distinct().ToList();
    }

    private static readonly Font F = new("Microsoft YaHei", 12F);          // 全站统一字号，不加粗
    private static readonly Font StarF = new("Microsoft YaHei", 16F);      // 收藏星号
    private static readonly CompareInfo CI = CultureInfo.GetCultureInfo("zh-CN").CompareInfo;

    private JsonArray _movies = new();
    private readonly Dictionary<string, JsonObject> _byId = new(StringComparer.OrdinalIgnoreCase);
    private string _potPlayer = "";

    private FlowLayoutPanel _toolbar = null!;
    private FlowLayoutPanel _catPanel = null!;
    private readonly Dictionary<string, Button> _catButtons = new();
    private readonly Dictionary<string, string> _catLabels = new();
    private TextBox _search = null!;
    private Button _clearSearch = null!;   // 搜索框内的圆形小 X
    private ComboBox _scope = null!;
    private string _searchScope = "片名";
    private CheckBox _favTop = null!;
    private FastGrid _grid = null!;
    private PlayStrip _playStrip = null!;   // 右侧固定播放列（不随横向滚动）
    private int _actorColCount = 1;         // 动态演员列数（一人一列）
    private Label _potTip = null!;
    private WebView2? _web;                    // 后台卡片墙，Load 后异步初始化
    private Button? _btnCards, _btnList;
    private bool _cardLoading = false, _cardReady = false;
    private bool _showingCards = false;            // 当前是否显示卡片墙（原生筛选变化时据此同步卡片）
    private int _cardDataVersion = 1;              // 卡片数据版本：每次 WriteDataJs 递增，网页据此判断是否需重新加载 data.js
    private OverviewPopup? _ovPopup;          // 简介悬浮弹窗（鼠标移入可停留、移出即关）
    private System.Windows.Forms.Timer? _ovHideTimer;   // 纯位置轮询：鼠标离开简介列且不在弹窗上才关
    private DateTime _ovShownAt;              // 弹窗显示时刻（用于宽限期，避免移动途中误关）

    private string _curCat = "__all";
    private bool _favTopOn = false;
    private string _keyword = "";
    private string _sortBy = "Saved";    // 默认按保存日期排序
    private bool _sortAsc = false;       // 降序：最新保存的排在最前
    private readonly List<Row> _allRows = new();
    private readonly BindingList<Row> _view = new();

    public NativeMainForm()
    {
        Text = "CineFolio";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Normal;
        ClientSize = new Size(1500, 900);
        MinimumSize = new Size(900, 600);
        Font = F;
        AutoScaleMode = AutoScaleMode.Dpi;
        try
        {
            var ico = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (ico != null) Icon = ico;
        }
        catch { }

        BuildToolbar();
        BuildCatBar();
        BuildGrid();
        _playStrip = new PlayStrip(_grid, id => PlayMovie(id));
        Controls.Add(_playStrip);
        _playStrip.BringToFront();
        _grid.Scroll += (_, _) => _playStrip.Invalidate();
        _grid.Paint += (_, _) => _playStrip.Invalidate();   // 滚动/重绘后同步右侧固定播放列
        _grid.SelectionChanged += (_, _) => _playStrip.Invalidate();
        _grid.CurrentCellChanged += (_, _) => _playStrip.Invalidate();
        Resize += (_, _) => LayoutContent();  // 窗口缩放时重算列表位置
        Load += async (_, _) =>
        {
            LoadAll();                       // 原生列表立即显示，不等 WebView
            LayoutContent();                 // 手动定位列表（Y = 工具栏 + 分类栏高度）
            await InitCardViewAsync();       // 后台再加载卡片墙
        };
        SetupOverviewTip();
    }

    /// <summary>
    /// 简介列悬浮弹窗：鼠标停在选中行的简介单元格上弹出完整简介（14F 大字）；
    /// 两种触发：① 鼠标移入选中行的简介列；② 点击简介单元格选中该行（此时鼠标已在列上，不会再触发移入）。
    /// 鼠标移入弹窗则保持显示，移出简介列且不在弹窗上则延迟关闭。
    /// 不再用 DataGridView 内部 ToolTip。
    /// </summary>
    private void SetupOverviewTip()
    {
        // 纯位置轮询：每 150ms 检查一次鼠标，只有既不在简介单元格、也不在弹窗上才关闭。
        // 不再依赖 CellMouseLeave / MouseLeave 事件启停定时器——事件顺序不稳，鼠标移向弹窗途中会被误关。
        _ovHideTimer = new System.Windows.Forms.Timer { Interval = 150 };
        _ovHideTimer.Tick += (_, _) =>
        {
            var pop = _ovPopup;
            if (pop == null || !pop.Visible) { _ovHideTimer!.Stop(); return; }
            if ((DateTime.Now - _ovShownAt).TotalMilliseconds < 700) return;  // 显示宽限期：给用户移到弹窗的时间
            if (IsMouseOnOverviewCell() || IsMouseOnPopup()) return;           // 仍在简介列或弹窗上：保持
            HideOverviewPopup();
        };

        _grid.CellMouseEnter += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _view.Count) return;
            if (_grid.Columns[e.ColumnIndex].Name != "Overview") return;  // 不立即关，交给轮询判定
            // 只认选中行：鼠标移到非选中行的简介列不弹，避免挡住右侧播放按钮
            if (_grid.CurrentRow == null || e.RowIndex != _grid.CurrentRow.Index) return;
            ShowOverviewPopup(_view[e.RowIndex].Overview);
        };

        // 点击简介单元格时该行才成为选中行，鼠标原本就停在这一列上、不会再触发 CellMouseEnter
        _grid.CellMouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.RowIndex < 0 || e.RowIndex >= _view.Count) return;
            if (_grid.Columns[e.ColumnIndex].Name != "Overview") return;
            // CellMouseUp 时 CurrentRow 已切换到点击行，弹出该行简介
            if (_grid.CurrentRow == null || e.RowIndex != _grid.CurrentRow.Index) return;
            ShowOverviewPopup(_view[e.RowIndex].Overview);
        };
    }

    /// <summary>判断鼠标是否停在弹窗窗口内（含边框，用屏幕坐标最可靠）。</summary>
    private bool IsMouseOnPopup()
    {
        return _ovPopup != null && _ovPopup.Visible && _ovPopup.Bounds.Contains(Cursor.Position);
    }

    /// <summary>判断当前鼠标是否停在某个简介单元格上。</summary>
    private bool IsMouseOnOverviewCell()
    {
        var p = _grid.PointToClient(Cursor.Position);
        var hit = _grid.HitTest(p.X, p.Y);
        // 与弹出条件一致：只有选中行的简介单元格才算"停在简介上"
        return hit.Type == DataGridViewHitTestType.Cell && hit.ColumnIndex >= 0 &&
               hit.RowIndex >= 0 && hit.RowIndex < _view.Count &&
               _grid.Columns[hit.ColumnIndex].Name == "Overview" &&
               _grid.CurrentRow != null && hit.RowIndex == _grid.CurrentRow.Index;
    }

    private void ShowOverviewPopup(string overview)
    {
        _ovPopup ??= new OverviewPopup();
        var text = string.IsNullOrWhiteSpace(overview)
            ? "（暂无简介，点「搜取影片信息」可补全）"
            : overview.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        _ovPopup.ShowNearCursor(text);
        _ovShownAt = DateTime.Now;      // 记录显示时刻，轮询据此给 700ms 宽限期
        _ovHideTimer?.Start();          // 启动纯位置轮询（不依赖鼠标事件）
    }

    private void HideOverviewPopup()
    {
        _ovHideTimer?.Stop();
        if (_ovPopup != null) { _ovPopup.Hide(); }
    }

    /// <summary>简介悬浮弹窗：只读、无边框、不抢焦点、跟随鼠标；内容超出可滚动，完整显示简介。</summary>
    private sealed class OverviewPopup : Form
    {
        private readonly Panel _scroll;
        private readonly Label _label;

        public OverviewPopup()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(255, 253, 246);
            ForeColor = Color.FromArgb(40, 44, 52);
            Padding = new Padding(14);
            MinimumSize = new Size(260, 100);
            MaximumSize = new Size(680, 560);

            // 滚动容器：Label 只限制宽度用于折行、不限制高度，超长简介靠滚动完整浏览（不截断）
            _scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BackColor };
            _label = new Label
            {
                AutoSize = true, MaximumSize = new Size(590, 0),   // 高度 0 = 不限制
                Font = new Font("Microsoft YaHei", 18F),
                ForeColor = ForeColor, BackColor = BackColor,
                Text = ""
            };
            _scroll.Controls.Add(_label);
            Controls.Add(_scroll);

            // 边框：用一个 Panel 模拟细边框（Form 无边框时画不出来）
            Paint += (_, pe) =>
            {
                using var pen = new Pen(Color.FromArgb(214, 218, 224));
                pe.Graphics.DrawRectangle(pen, new Rectangle(0, 0, Width - 1, Height - 1));
            };
        }

        public void ShowNearCursor(string text)
        {
            _label.Text = text;
            // 宽度固定（内容按 590 折行 + 内边距 + 滚动条余量）；高度按内容自适应，最多 560，超出由滚动容器完整浏览
            int w = 640;
            int h = Math.Min(560, Math.Max(100, _label.Height + Padding.Vertical + 6));
            _scroll.AutoScrollPosition = Point.Empty;   // 每次显示从头开始
            Size = new Size(w, h);

            var mouse = Cursor.Position;
            var scr = Screen.FromPoint(mouse).WorkingArea;
            int x = mouse.X + 14, y = mouse.Y + 14;
            if (x + w > scr.Right - 8) x = mouse.X - w - 14;
            if (y + h > scr.Bottom - 8) y = mouse.Y - h - 14;
            Location = new Point(Math.Max(scr.Left + 4, x), Math.Max(scr.Top + 4, y));
            if (!Visible) Show();
        }

        protected override bool ShowWithoutActivation => true;
    }

    /// <summary>手动布局：列表 Y = 工具栏底 + 分类栏底，高度 = 客户区 - Y。分类/列表彻底分离，不依赖 Dock 顺序。</summary>
    private void LayoutContent()
    {
        if (_grid == null) return;
        int top = Math.Max(_toolbar.Bottom, _catPanel.Bottom);
        int h = Math.Max(0, ClientSize.Height - top);
        // 右侧固定播放列 + 保留原生垂直滚动条的位置，避免遮住滚动条
        int playW = PlayStrip.TotalWidth;
        int gridW = Math.Max(240, ClientSize.Width - playW);
        _grid.SetBounds(0, top, gridW, h);
        _playStrip.SetBounds(gridW, top, ClientSize.Width - gridW, h);
        if (_web != null) _web.SetBounds(0, top, ClientSize.Width, h);
    }

    private static string FindProgramDir(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir != null)
        {
            // 锚点用目录而非 json 文件：data\ 里放 webview2 缓存，MovieManager\wwwroot 是卡片墙前端，
            // 两者都必须存在；data\movies.json 只作梳理基础数据，删除也不影响定位。
            if (Directory.Exists(Path.Combine(dir.FullName, "data")) &&
                Directory.Exists(Path.Combine(dir.FullName, "MovieManager", "wwwroot")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return start;
    }

    /// <summary>绿色版：在本程序目录下查找随包携带的 WebView2 固定版运行时目录。</summary>
    private static string? FindLocalWebView2Runtime()
    {
        try
        {
            var root = Path.Combine(ProgramDir, "WebView2Runtime");
            if (!Directory.Exists(root)) return null;
            // CAB 解压后目录名带版本号，msedgewebview2.exe 就在该目录根部。
            var exe = Directory.EnumerateFiles(root, "msedgewebview2.exe", System.IO.SearchOption.AllDirectories)
                .FirstOrDefault();
            return exe == null ? null : Path.GetDirectoryName(exe);
        }
        catch { return null; }
    }

    /* ---------------- UI 构建 ---------------- */

    /// <summary>高质量加载图标：从 PNG 以双三次插值 + 高质平滑缩放到 size×size 透明位图（避免锯齿）。</summary>
    private static Bitmap? LoadIconHiQuality(string path, int size)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read);
            using var img = Image.FromStream(fs);
            var ico = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(ico))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(img, new Rectangle(0, 0, size, size),
                    new Rectangle(0, 0, img.Width, img.Height), GraphicsUnit.Pixel);
            }
            return ico;
        }
        catch { return null; }
    }

    private void BuildToolbar()
    {
        _toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            BackColor = Color.White, Padding = new Padding(12, 8, 12, 8), Margin = Padding.Empty
        };

        const int ROW_H = 34;   // 工具栏统一行高：所有控件同高 → Y 向居中对齐
        int W(string s) => TextRenderer.MeasureText(s, F).Width + 12;   // 按字体测量宽度，避免固定宽度截断
        // 原「共 N 部」统计已删除（与分类栏首项「全部影片(N)」重复）。
        // countSlot = 它原先占位的总宽（Width + 左右 Margin 12+12），用于让片名下拉/搜索框左移而搜索框右边缘保持原位。
        int countSlot = Math.Max(W("共 1769 部"), 90) + 24;
        _scope = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Width = 88, Height = ROW_H,
            DataSource = new[] { "片名", "演员", "导演", "简介", "全域" },
            Margin = new Padding(0, 0, 8, 0)
        };
        _scope.SelectedItem = _searchScope;
        _scope.SelectedIndexChanged += (_, _) =>
        {
            _searchScope = _scope.SelectedItem?.ToString() ?? "片名";
            _search.PlaceholderText = _searchScope switch
            {
                "演员" => "搜索演职员…", "导演" => "搜索导演…", "简介" => "搜索简介…",
                "全域" => "搜索全部字段…", _ => "搜索片名…"
            };
            RefreshData();
        };
        // 搜索框 + 框内右侧圆形小 X（清除搜索词）
        // 宽度 += countSlot：删除统计后左边缘随片名下拉一起左移，右边缘仍停在原处
        // searchWrap 自带边框，图标/文字/清除按钮同处框内；TextBox 去边框由外层统一画框
        var searchWrap = new Panel
        {
            Width = 240 + countSlot, Height = ROW_H, Margin = new Padding(0, 0, 10, 0),
            BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White
        };
        // 单行 TextBox 的文字贴顶，WinForms 会忽略它的上下 Padding。
        // 用一层 Fill 面板承载，把 TextBox 固定为较小高度后手动垂直居中，
        // 这样框高仍与工具栏 ROW_H 一致，文字却在 Y 轴居中。
        const int SEARCH_TEXT_H = 22;
        // TextBox 自身还有约 2px 内左边距，故这里右移 4px，
        // 使「图标右缘→文字」≈「框左缘→图标」≈6px。
        const int SEARCH_TEXT_LEFT = 4;
        int SearchTextY() => (ROW_H - SEARCH_TEXT_H) / 2;
        var searchTextSlot = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty };
        _search = new TextBox
        {
            PlaceholderText = "搜索片名…", BorderStyle = BorderStyle.None,
            Location = new Point(SEARCH_TEXT_LEFT, SearchTextY()),
            Size = new Size(1, SEARCH_TEXT_H)
        };
        searchTextSlot.Resize += (_, _) =>
        {
            _search.Location = new Point(SEARCH_TEXT_LEFT, SearchTextY());
            _search.Width = Math.Max(1, searchTextSlot.ClientSize.Width - SEARCH_TEXT_LEFT);
        };
        searchTextSlot.Controls.Add(_search);
        _search.TextChanged += (_, _) =>
        {
            _keyword = _search.Text.Trim();
            _clearSearch.Visible = _search.Text.Length > 0;
            RefreshData();
        };
        _clearSearch = new Button
        {
            Text = "", Dock = DockStyle.Right, Width = 30,
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, Cursor = Cursors.Hand
        };
        _clearSearch.FlatAppearance.BorderSize = 0;
        _clearSearch.FlatAppearance.MouseOverBackColor = Color.White;
        _clearSearch.FlatAppearance.MouseDownBackColor = Color.White;
        _clearSearch.Paint += (_, pe) => DrawClearX(pe.Graphics, _clearSearch.ClientRectangle,
            _clearSearch.ClientRectangle.Contains(_clearSearch.PointToClient(Cursor.Position)));
        _clearSearch.Click += (_, _) => { _search.Clear(); _search.Focus(); };
        _clearSearch.Visible = false;

        // 搜索框左侧放大镜图标（沿用关于图标的高质量缩放算法，避免锯齿）
        // 原先 18px 源图放进 26×34 面板后 Zoom 会放大到 26px，且贴左边框。
        // 现在固定 21px（约 0.8 倍），上/下留白 (34-21)/2 ≈ 6px，左留白也为 6px。
        const int SEARCH_ICON_SIZE = 21;
        const int SEARCH_ICON_PAD = (ROW_H - SEARCH_ICON_SIZE) / 2;
        var searchIcon = new Panel
        {
            Dock = DockStyle.Left, Width = SEARCH_ICON_SIZE + SEARCH_ICON_PAD,
            BackColor = Color.White
        };
        var searchIcoPath = Path.Combine(ProgramDir, "MovieManager", "search.png");
        if (!File.Exists(searchIcoPath)) searchIcoPath = Path.Combine(BinDir, "search.png");
        var searchIco = LoadIconHiQuality(searchIcoPath, SEARCH_ICON_SIZE);
        if (searchIco != null)
        {
            searchIcon.Controls.Add(new PictureBox
            {
                Image = searchIco,
                SizeMode = PictureBoxSizeMode.Normal,   // 不再 Zoom 放大
                Size = new Size(SEARCH_ICON_SIZE, SEARCH_ICON_SIZE),
                Location = new Point(SEARCH_ICON_PAD, SEARCH_ICON_PAD),
                BackColor = Color.White
            });
        }
        // 图标占左侧固定宽度；Fill 面板自动从图标右侧起，文字不压图标
        searchWrap.Controls.Add(searchTextSlot); // Fill：承载垂直居中的 TextBox
        searchWrap.Controls.Add(_clearSearch);   // Right：右侧清除 X
        searchWrap.Controls.Add(searchIcon);     // Left：左侧放大镜

        // 去掉星号；左侧留空(24px)让复选框右移、与搜索框保持距离
        _favTop = new CheckBox { Text = "收藏置顶", Width = W("收藏置顶") + 20, Height = ROW_H, Margin = new Padding(24, 0, 10, 0) };
        _favTop.CheckedChanged += (_, _) => { _favTopOn = _favTop.Checked; RefreshData(); };

        var btnInfer = new Button { Text = "🔄 推断分类", Width = W("🔄 推断分类") + 16, Height = ROW_H, Margin = new Padding(0, 0, 8, 0) };
        btnInfer.Click += (_, _) => InferCategories();
        var btnPot = new Button { Text = "⚙️ 播放器", Width = W("⚙️ 播放器") + 16, Height = ROW_H, Margin = new Padding(0, 0, 8, 0) };
        btnPot.Click += (_, _) => SetPotPlayer();

        // 视图切换：原生列表 / WebView 卡片墙（后台预加载）
        var vs = new Panel { Width = 148, Height = ROW_H, Margin = new Padding(2, 0, 10, 0) };
        _btnList = new Button { Text = "☰ 列表", Width = 74, Height = ROW_H, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(104, 104, 165), ForeColor = Color.White, Location = new Point(0, 0) };
        _btnList.FlatAppearance.BorderColor = Color.FromArgb(104, 104, 165);
        _btnCards = new Button { Text = "▦ 卡片", Width = 74, Height = ROW_H, FlatStyle = FlatStyle.Flat, Location = new Point(74, 0) };
        _btnCards.FlatAppearance.BorderColor = Color.FromArgb(227, 230, 234);
        _btnList.Click += (_, _) => SwitchView(list: true);
        _btnCards.Click += (_, _) => SwitchView(list: false);
        vs.Controls.AddRange(new Control[] { _btnList, _btnCards });

        _potTip = new Label { Text = "", Width = W("⚠️ 未找到播放器") + 6, Height = ROW_H, TextAlign = System.Drawing.ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(100, 106, 115), Margin = new Padding(6, 0, 0, 0) };

        // 播放历史：工具栏右侧，与前面按钮同高(ROW_H)、同字体(F 12F)、文字默认垂向居中
        var btnHistory = new Button { Text = "🕐 播放历史", Width = W("🕐 播放历史") + 16, Height = ROW_H, Margin = new Padding(4, 0, 0, 0) };
        btnHistory.Click += (_, _) => ShowPlayHistory();

        // 关于：工具栏最右侧图标按钮（about.png）
        // 用 NoFocusButton：重写 ShowFocusCues 去掉点击后围绕图标的焦点方框
        var btnAbout = new NoFocusButton
        {
            Width = ROW_H + 4, Height = ROW_H, Margin = new Padding(6, 0, 0, 0),
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, Cursor = Cursors.Hand
        };
        btnAbout.FlatAppearance.BorderSize = 0;
        try
        {
            var aboutPath = Path.Combine(ProgramDir, "MovieManager", "about.png");
            if (!File.Exists(aboutPath)) aboutPath = Path.Combine(BinDir, "about.png");
            var aboutIco = LoadIconHiQuality(aboutPath, ROW_H - 6);
            if (aboutIco != null) btnAbout.Image = aboutIco;
            else btnAbout.Text = "ⓘ";
        }
        catch { btnAbout.Text = "ⓘ"; }
        btnAbout.Click += (_, _) => ShowAbout();

        // 关于按钮定位：右边缘对齐数据网格右侧滚动条的右边缘（红圈处，紧邻播放历史），而非工具栏最右。
        // 滚动条右缘 = 网格右缘 = 工具栏宽 - PlayStrip.TotalWidth（播放列总宽）。
        var aboutSpacer = new Panel { Height = ROW_H, Width = 0, Margin = Padding.Empty };
        int aboutLayoutGuard = 0;
        _toolbar.Layout += (_, _) =>
        {
            if (aboutLayoutGuard > 0 || _toolbar.ClientSize.Width <= 0) return;
            aboutLayoutGuard++;
            try
            {
                int used = 0;
                foreach (Control c in _toolbar.Controls)
                    if (c != aboutSpacer && c != btnAbout) used += c.Width + c.Margin.Left + c.Margin.Right;
                int targetLeft = _toolbar.ClientSize.Width - PlayStrip.TotalWidth - btnAbout.Width;
                int spacer = targetLeft - _toolbar.Padding.Left - used - btnAbout.Margin.Left;
                aboutSpacer.Width = Math.Max(0, spacer);
            }
            finally { aboutLayoutGuard--; }
        };

        // 顺序：播放器移至列表/卡片之后、播放器已就绪之前（同类控件相邻）；去掉已删除的 _count
        _toolbar.Controls.AddRange(new Control[] { _scope, searchWrap, _favTop, btnInfer, vs, btnPot, _potTip, btnHistory, aboutSpacer, btnAbout });
        Controls.Add(_toolbar);
    }

    /// <summary>绘制圆形小 X（清除搜索词），hover 时变灰。</summary>
    private static void DrawClearX(Graphics g, Rectangle r, bool hover)
    {
        int d = Math.Min(r.Width, r.Height) - 8;
        if (d < 8) return;
        var box = new Rectangle(r.Left + (r.Width - d) / 2, r.Top + (r.Height - d) / 2, d, d);
        using var path = new GraphicsPath();
        path.AddEllipse(box);
        using var bg = new SolidBrush(hover ? Color.FromArgb(224, 226, 230) : Color.FromArgb(238, 240, 243));
        g.FillEllipse(bg, box);
        using var fg = new Pen(Color.FromArgb(110, 118, 129), 1.8F);
        int pad = d / 3;
        g.DrawLine(fg, box.Left + pad, box.Top + pad, box.Right - pad, box.Bottom - pad);
        g.DrawLine(fg, box.Right - pad, box.Top + pad, box.Left + pad, box.Bottom - pad);
    }

    private void BuildCatBar()
    {
        _catPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight, BackColor = Color.White,
            Padding = new Padding(10, 6, 10, 6), Margin = Padding.Empty
        };

        var defs = new List<(string id, string label)>
        {
            ("__all", "全部影片"), ("__fav", "个人收藏"), ("__uncat", "未分类")
        };
        defs.AddRange(GENRES.Select(g => (g, g)));
        defs.AddRange(REGIONS.Select(r => (r, r)));

        foreach (var (id, label) in defs)
        {
            var b = new Button
            {
                Tag = id, AutoSize = true, FlatStyle = FlatStyle.Flat,
                BackColor = Color.White, ForeColor = Color.FromArgb(31, 35, 41),
                Margin = new Padding(3, 3, 3, 3), Padding = new Padding(4, 8, 4, 8),
                MinimumSize = new Size(0, 42)
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(227, 230, 234);
            b.Click += (_, _) =>
            {
                _curCat = id;
                // 点击分类时清空搜索框（有文字才清，避免无谓刷新）
                if (_search.Text.Length > 0) _search.Clear();
                UpdateCatButtons();
                RefreshData();
            };
            _catPanel.Controls.Add(b);
            _catButtons[id] = b;
            _catLabels[id] = label;
        }

        // 导入电影按钮：独立于分类，不进 _catButtons（否则计数逻辑会覆盖文字/颜色）
        var btnImport = new Button
        {
            Text = "➕ 导入电影", AutoSize = true, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0x58, 0x87, 0x69), ForeColor = Color.White,
            Margin = new Padding(3, 3, 3, 3), Padding = new Padding(4, 8, 4, 8),
            MinimumSize = new Size(0, 42)
        };
        btnImport.FlatAppearance.BorderColor = Color.FromArgb(0x58, 0x87, 0x69);
        btnImport.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x4C, 0x76, 0x5B);
        btnImport.Click += (_, _) => ImportMovies();
        _catPanel.Controls.Add(btnImport);

        Controls.Add(_catPanel);
    }

    private void BuildGrid()
    {
        _grid = new FastGrid
        {
            // 不用 Dock.Fill：由 LayoutContent() 手动计算位置，避免被 Top 面板盖住表头
            AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            ReadOnly = true, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoGenerateColumns = false,              // 关键：禁止自动生成重复列（Id/KTitle/KRelease...）
            ColumnHeadersVisible = true,              // 确保表头行显示
            ColumnHeadersHeight = 40,                 // 显式高度，避免 DPI 缩放把表头算成 0
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            AllowUserToResizeRows = false,                 // 禁止拖动改变行高（列表无换行，行高固定 34）
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None, BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None, GridColor = Color.FromArgb(227, 230, 234),
            Font = F, RowTemplate = { Height = 34 }
        };
        // 列顺序：序号 / 片名 / 发行日期 / 保存日期 / 影片大小 / 导演 / 演员(动态多列) ；播放为右侧固定列
        // 收藏不再单独占一列：片名前的红色★即表示个人收藏
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "No", HeaderText = "序号", Width = 56, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "片名", DataPropertyName = "Title", Width = 300, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Programmatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Release", HeaderText = "发行日期", DataPropertyName = "Release", Width = 110, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Programmatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Saved", HeaderText = "保存日期", DataPropertyName = "Saved", Width = 110, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Programmatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Size", HeaderText = "影片大小", DataPropertyName = "Size", Width = 96, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Programmatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Director", HeaderText = "导演", DataPropertyName = "Director", Width = 130, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Programmatic });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Actor", HeaderText = "演员", Width = 120, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Programmatic,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 120 });

        _grid.DataSource = _view;
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex < 0) return;
            var name = _grid.Columns[e.ColumnIndex].Name;
            if (name == "Play") return;
            if (_sortBy == name) _sortAsc = !_sortAsc;
            else { _sortBy = name; _sortAsc = name != "Size"; }
            RefreshData();
        };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _view.Count) return;
            OpenDetail(_view[e.RowIndex].Id);
        };
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.RowIndex < _view.Count && _view[e.RowIndex].KFav)
                e.CellStyle.BackColor = Color.FromArgb(255, 253, 246);
        };
        // 自绘：收藏红星、片名红星、演员每人一列
        _grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _view.Count) return;
            var row = _view[e.RowIndex];
            var colName = _grid.Columns[e.ColumnIndex].Name;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

            if (colName == "No")
            {
                e.Handled = true;
                e.PaintBackground(e.CellBounds, true);
                TextRenderer.DrawText(e.Graphics, (e.RowIndex + 1).ToString(), e.CellStyle.Font ?? F,
                    e.CellBounds, e.CellStyle.ForeColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                return;
            }
            if (colName == "Title" && row.KFav)
            {
                e.Handled = true;
                e.PaintBackground(e.CellBounds, true);
                var font = e.CellStyle.Font ?? F;
                const string star = "★ ";
                var starSize = TextRenderer.MeasureText(e.Graphics, star, StarF, Size.Empty, flags);
                TextRenderer.DrawText(e.Graphics, star, StarF, e.CellBounds, Color.FromArgb(229, 57, 53), flags);
                var textRect = new Rectangle(e.CellBounds.X + starSize.Width, e.CellBounds.Y,
                    e.CellBounds.Width - starSize.Width, e.CellBounds.Height);
                TextRenderer.DrawText(e.Graphics, row.KTitle, font, textRect, e.CellStyle.ForeColor,
                    flags | TextFormatFlags.EndEllipsis);
                return;
            }
            int ai = ActorIndex(colName);
            if (ai >= 0)
            {
                e.Handled = true;
                e.PaintBackground(e.CellBounds, true);
                var text = ai < row.ActorList.Count ? row.ActorList[ai] : "";
                TextRenderer.DrawText(e.Graphics, text, e.CellStyle.Font ?? F, e.CellBounds,
                    e.CellStyle.ForeColor, flags | TextFormatFlags.EndEllipsis);
                return;
            }
            if (colName == "Overview")
            {
                e.Handled = true;
                e.PaintBackground(e.CellBounds, true);
                // 简介里的换行/制表统一压成空格，保证单元格内严格单行 + 省略号
                var overview = row.Overview.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
                TextRenderer.DrawText(e.Graphics, overview, e.CellStyle.Font ?? F, e.CellBounds,
                    e.CellStyle.ForeColor, flags | TextFormatFlags.EndEllipsis);
            }
        };
        Controls.Add(_grid);
    }

    private static int ActorIndex(string columnName)
    {
        if (columnName == "Actor") return 0;
        if (columnName.StartsWith("Actor", StringComparison.Ordinal) &&
            int.TryParse(columnName.Substring(5), out var n) && n > 1) return n - 1;
        return -1;
    }

    private static string ActorHeader(string columnName)
    {
        int i = ActorIndex(columnName);
        if (i < 0) return "演员";
        return _actorColCountStatic <= 1 ? "演员" : "演员" + (i + 1);
    }
    private static int _actorColCountStatic = 1;

    /* ---------------- 数据加载 ---------------- */
    private void LoadAll()
    {
        LoadConfig();
        LoadMovies();
        BuildRows();
        UpdateCatButtons();
        RefreshData();
        _potTip.Text = string.IsNullOrWhiteSpace(_potPlayer) ? "⚠️ 未找到播放器" : "✅ 播放器已就绪";
    }

    /* ---------------- 后台 WebView 卡片墙 ---------------- */
    private static readonly string WebRoot = Path.Combine(ProgramDir, "MovieManager", "wwwroot");
    private static readonly string DataJsFile = Path.Combine(WebRoot, "data.js");

    private async Task InitCardViewAsync()
    {
        _cardLoading = true;
        try
        {
            // 刷新卡片墙数据（原生侧改过收藏/片名后同步）
            WriteDataJs();

            _web = new WebView2 { Dock = DockStyle.None, Visible = false, DefaultBackgroundColor = Color.White };
            Controls.Add(_web);
            _web.SendToBack();   // 隐藏时不参与布局、不遮挡原生列表

            // 绿色版：优先用随包解压到本地的 WebView2 固定版运行时；
            // 没找到时仍回退到系统 Evergreen 运行时（普通安装版行为不变）。
            var localRt = FindLocalWebView2Runtime();
            var env = localRt == null
                ? await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(DataDir, "webview2"))
                : await CoreWebView2Environment.CreateAsync(browserExecutableFolder: localRt,
                    userDataFolder: Path.Combine(DataDir, "webview2"));
            await _web.EnsureCoreWebView2Async(env);

            var core = _web.CoreWebView2;
            core.SetVirtualHostNameToFolderMapping("app.local", WebRoot, CoreWebView2HostResourceAccessKind.Allow);
            core.SetVirtualHostNameToFolderMapping("media.local", DataDir, CoreWebView2HostResourceAccessKind.Allow);
            core.NewWindowRequested += (_, e) => { e.Handled = true; if (!string.IsNullOrWhiteSpace(e.Uri)) OpenUrl(e.Uri); };
            _web.WebMessageReceived += CardMessage;
            // 嵌入原生窗口：隐藏卡片墙自带的顶栏/分类栏，只保留卡片区；原生那一行负责筛选并状态同步
            _web.NavigationCompleted += async (_, _) =>
            {
                try
                {
                    await _web.ExecuteScriptAsync(
                        "document.getElementById('topbar').style.display='none';" +
                        "document.getElementById('catbar').style.display='none';" +
                        "document.getElementById('list-head').style.display='none';" +
                        "document.getElementById('list').style.display='none';");
                    SyncCardState();
                }
                catch { }
            };
            _web.Source = new Uri("http://app.local/index.html");
            _cardReady = true;
            LayoutContent();   // 卡片墙就绪后同步到内容区位置
        }
        catch (Exception ex)
        {
            _btnCards!.Text = "▦ 卡片(不可用)";
            _btnCards.Enabled = false;
            System.Diagnostics.Debug.WriteLine("卡片墙加载失败: " + ex.Message);
        }
        finally { _cardLoading = false; }
    }

    private void WriteDataJs()
    {
        try
        {
            // 卡片墙必须与原生列表用同一套分类：category 为空的影片按文件名关键词推断后，
            // 以数组形式写入导出数据（不改 movies.json 原始数据）。否则卡片墙读到空分类，
            // 会出现「分类按钮显示 24 部、卡片只显示 4 部」的不一致。
            var export = new JsonArray();
            foreach (var node in _movies)
            {
                if (node is not JsonObject m) { export.Add(JsonNode.Parse(node?.ToJsonString() ?? "null")); continue; }
                // 通过序列化副本再解析，得到独立克隆（.NET 6 的 JsonNode 无 DeepClone）
                var clone = JsonNode.Parse(m.ToJsonString())!.AsObject();
                bool hasCats = clone["category"] is JsonArray ca && ca.Count > 0;
                if (!hasCats)
                {
                    var inferred = InferCats(m);
                    var arr = new JsonArray();
                    foreach (var c in inferred) arr.Add(c);
                    clone["category"] = arr;
                }
                export.Add(clone);
            }
            var json = export.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
            _cardDataVersion++;   // 数据发生变化：递增版本，网页收到后重新加载 data.js
            var cfg = JsonSerializer.Serialize(new { potplayerFound = !string.IsNullOrWhiteSpace(_potPlayer), potplayer = _potPlayer.Replace("\\", "/"), programDir = ProgramDir.Replace("\\", "/"), dataVersion = _cardDataVersion });
            File.WriteAllText(DataJsFile, "window.MOVIES=" + json + ";\nwindow.CFG=" + cfg + ";\n");
        }
        catch { }
    }

    private void SwitchView(bool list)
    {
        if (_btnList == null || _btnCards == null) return;
        _showingCards = !list;
        if (!list && !_cardReady)
        {
            if (_cardLoading) MessageBox.Show("卡片墙正在后台加载，请稍候再点。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        // 手动定位：两者共用同一块内容区，只切换可见性，不依赖 Dock
        _grid.Visible = list;
        if (_web != null)
        {
            _web.Visible = !list;
            if (!list) { _web.BringToFront(); SyncCardState(); } else _web.SendToBack();
        }
        LayoutContent();
        _btnList.BackColor = list ? Color.FromArgb(104, 104, 165) : Color.White;
        _btnList.ForeColor = list ? Color.White : Color.FromArgb(31, 35, 41);
        _btnCards.BackColor = list ? Color.White : Color.FromArgb(104, 104, 165);
        _btnCards.ForeColor = list ? Color.FromArgb(31, 35, 41) : Color.White;
    }

    /// <summary>把原生工具栏的分类/搜索/收藏置顶/排序状态同步给卡片墙，让卡片跟随原生那一行筛选。</summary>
    private void SyncCardState()
    {
        if (_web == null || !_cardReady) return;
        // 原生排序名 → app.js 排序名（片名/发行/保存/导演/演员/大小）
        string jsSort = _sortBy switch
        {
            "Title" => "title", "Release" => "year", "Saved" => "mtime",
            "Director" => "director", "Actor" => "actors", "Size" => "size",
            _ => "title"
        };
        var obj = new JsonObject
        {
            ["cat"] = _curCat,
            ["keyword"] = _keyword,
            ["scope"] = _searchScope,
            ["favTop"] = _favTopOn,
            ["sortBy"] = jsSort,
            ["sortAsc"] = _sortAsc,
            ["dataVersion"] = _cardDataVersion
        };
        try { _ = _web.ExecuteScriptAsync("window.applyNativeState(" + obj.ToJsonString() + ");"); }
        catch { }
    }

    private async void CardMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        JsonObject? msg;
        try { msg = JsonNode.Parse(e.WebMessageAsJson)?.AsObject(); } catch { return; }
        if (msg == null) return;
        var action = msg["action"]?.GetValue<string>() ?? "";
        var id = msg["id"]?.GetValue<string>() ?? "";
        switch (action)
        {
            case "play": PlayMovie(id); break;
            case "openDetail": OpenDetail(id); break;   // 卡片点击：打开原生详情窗，与列表式一致
            case "openFolder": OpenFolder(id); break;
            case "openLink":
                var url = msg["url"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrWhiteSpace(url)) OpenUrl(url);
                break;
            case "delete": DeleteMovie(id); break;
            case "setField": CardSetField(id, msg["field"]?.GetValue<string>() ?? "", msg["value"]); break;
            case "setPotPlayer": break;
        }
        await Task.CompletedTask;
    }

    private void CardSetField(string id, string field, JsonNode? value)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        if (field == "favorite")
        {
            var v = value?.GetValue<bool>() ?? false;
            m["favorite"] = JsonValue.Create(v);
            m["fav_manual"] = JsonValue.Create(v);
        }
        else if (field == "manual_title")
        {
            var v = value?.GetValue<string>() ?? "";
            m["manual_title"] = JsonValue.Create(v);
            if (!string.IsNullOrWhiteSpace(v)) m["title"] = JsonValue.Create(v);
        }
        else if (field == "category" && value is JsonArray)
            m[field] = JsonNode.Parse(value.ToJsonString());
        else if (field is "director" or "release_date")
            m[field] = JsonValue.Create(value?.GetValue<string>() ?? "");
        else return;
        SaveMovies();
        BuildRows();
        UpdateCatButtons();
        RefreshData();
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void LoadConfig()
    {
        _potPlayer = "";
        try
        {
            if (File.Exists(ConfigFile))
            {
                var cfg = JsonNode.Parse(File.ReadAllText(ConfigFile))?.AsObject();
                _potPlayer = cfg?["potplayer"]?.GetValue<string>() ?? "";
            }
        }
        catch { }
        if (string.IsNullOrWhiteSpace(_potPlayer) || !File.Exists(_potPlayer))
        {
            var candidates = new[]
            {
                @"D:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe",
                @"D:\Program Files\DAUM\PotPlayer\PotPlayer.exe",
                @"C:\Program Files\PotPlayer\PotPlayerMini64.exe",
                @"C:\Program Files (x86)\PotPlayer\PotPlayerMini64.exe",
            };
            _potPlayer = candidates.FirstOrDefault(File.Exists) ?? "";
        }
    }

    private void LoadMovies()
    {
        _byId.Clear();
        if (!File.Exists(MoviesFile)) { _movies = new JsonArray(); return; }
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(MoviesFile));
            _movies = node is JsonArray arr ? arr : new JsonArray();
        }
        catch { _movies = new JsonArray(); return; }
        foreach (var n in _movies)
        {
            if (n is not JsonObject o) continue;
            var id = S(o, "id");
            if (!string.IsNullOrEmpty(id)) _byId[id] = o;
        }
    }

    private void SaveMovies()
    {
        try
        {
            File.WriteAllText(MoviesFile, _movies.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            if (_cardReady) WriteDataJs();   // 卡片墙数据保持同步（下次切换/刷新即为最新）
        }
        catch (Exception ex) { MessageBox.Show("保存失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    /* ---------------- 行构建 / 筛选 / 排序 ---------------- */
    private void BuildRows()
    {
        _allRows.Clear();
        foreach (var m in _movies.OfType<JsonObject>())
        {
            var r = MakeRow(m);
            if (r != null) _allRows.Add(r);
        }
        _actorColCount = 2;   // 只显示演员1、演员2；其余演员在详情弹窗里看
        _actorColCountStatic = _actorColCount;
        RebuildActorColumns();
    }

    /// <summary>由一条影片数据构造显示行；供全量重建和抓取后单行更新共用。</summary>
    private static Row? MakeRow(JsonObject m)
    {
        var id = S(m, "id");
        if (string.IsNullOrEmpty(id)) return null;
        var cats = m["category"] is JsonArray ca && ca.Count > 0
            ? ca.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0).ToList()
            : InferCats(m);   // 数据未存分类时按关键词实时推断，分类栏立即可用
        var fav = B(m, "favorite");
        var actorArray = m["actors"] as JsonArray ?? m["cast"] as JsonArray;
        var actors = actorArray != null
            ? actorArray.Select(x => x is JsonObject o ? S(o, "name") : x?.GetValue<string>() ?? "")
                .Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
            : new List<string>();
        var sizeBytes = m["size"] is JsonValue sv && sv.TryGetValue<long>(out var l) ? l : 0L;
        var title = S(m, "title");
        return new Row
        {
            Id = id, Title = title,
            Release = DateOnly(S(m, "release_date", "year")), Saved = S(m, "mtime"),
            Director = S(m, "director"), Actor = string.Join(" / ", actors.Take(3)), ActorList = actors,
            Size = sizeBytes > 0 ? (sizeBytes / 1048576) + "MB" : "",
            FavText = fav ? "★" : "☆", PlayText = "▶",
            KTitle = title, KRelease = S(m, "release_date", "year"), KSaved = S(m, "mtime"),
            KDirector = S(m, "director"), KActor = actors.FirstOrDefault() ?? "",
            KSize = sizeBytes, KFav = fav, NoCat = cats.Count == 0,
            Cats = cats,
            // 默认搜索只查片名相关字段，不含 file_name（文件名里的数字会误命中）
            NameHay = string.Join(" ", title, S(m, "title_en"),
                string.Join(" ", m["aliases"] is JsonArray al ? al.Select(x => x?.GetValue<string>() ?? "") : Array.Empty<string>())),
            Overview = S(m, "overview"),
            AllHay = string.Join(" ", title, S(m, "title_en"), S(m, "file_name"),
                string.Join(" ", actors), S(m, "director"), S(m, "overview"),
                string.Join(" ", m["aliases"] is JsonArray al2 ? al2.Select(x => x?.GetValue<string>() ?? "") : Array.Empty<string>()))
        };
    }

    /// <summary>固定演员1、演员2两列 + 简介列（占满剩余宽度）；想看更多可横向拉宽窗口或双击看详情。</summary>
    private void RebuildActorColumns()
    {
        for (int i = _grid.Columns.Count - 1; i >= 0; i--)
        {
            var n = _grid.Columns[i].Name;
            if (n == "Actor" || n.StartsWith("Actor", StringComparison.Ordinal) || n == "Overview")
                _grid.Columns.RemoveAt(i);
        }
        // 演员1、演员2：固定宽度，各自显示一位主演
        for (int a = 0; a < _actorColCount; a++)
        {
            var name = a == 0 ? "Actor" : "Actor" + (a + 1);
            _grid.Columns.Insert(6 + a, new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = ActorHeader(name), Width = 130, ReadOnly = true,
                SortMode = a == 0 ? DataGridViewColumnSortMode.Programmatic : DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None, MinimumWidth = 100
            });
        }
        // 简介列：占满剩余宽度，单行省略号显示；窗口拉宽则显示更多
        _grid.Columns.Insert(6 + _actorColCount, new DataGridViewTextBoxColumn
        {
            Name = "Overview", HeaderText = "简介", DataPropertyName = "Overview",
            Width = 300, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 120,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                WrapMode = DataGridViewTriState.False
            }
        });
    }

    private void RefreshData()
    {
        IEnumerable<Row> q = _allRows;
        if (_curCat == "__fav") q = q.Where(r => r.KFav);
        else if (_curCat == "__uncat") q = q.Where(r => r.NoCat);
        else if (_curCat != "__all" && _catLabels.ContainsKey(_curCat)) q = q.Where(r => r.Cats.Contains(_curCat));
        if (_keyword.Length > 0)
        {
            var kw = _keyword;
            q = _searchScope switch
            {
                "演员" => q.Where(r => r.ActorList.Any(a => a.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)),
                "导演" => q.Where(r => r.KDirector.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0),
                "简介" => q.Where(r => r.Overview.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0),
                "全域" => q.Where(r => r.AllHay.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0),
                _ => q.Where(r => r.NameHay.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
            };
        }

        var list = q.ToList();
        list.Sort(CompareRows);
        _view.Clear();
        foreach (var r in list) _view.Add(r);
        UpdateSortGlyph();   // 已删除工具栏「共 N 部」统计（与分类栏首项重复），不再赋值
        _playStrip?.Invalidate();
        if (_showingCards && _cardReady) SyncCardState();   // 卡片墙打开时，原生筛选变化实时同步过去
    }

    /// <summary>
    /// 重建整表但保持视图不动：按 Id 复原「首屏行」和「选中行」，避免排序、滚动位置丢失。
    /// 用于删除等确实需要从列表移除行的场景（行还在时用 ReloadKeepView 原地替换即可）。
    /// </summary>
    private void RebuildKeepView(string? removedId = null)
    {
        int top = Math.Max(0, _grid.FirstDisplayedScrollingRowIndex);
        int curIndex = _grid.CurrentRow?.Index ?? -1;
        string? topId = top < _view.Count ? _view[top].Id : null;
        var cur = _grid.CurrentRow?.DataBoundItem as Row;
        string? curId = cur?.Id;

        BuildRows();
        UpdateCatButtons();
        RefreshData();

        // 选中行：仍在则按 Id 找回；被删（== removedId）则顺延到原索引位置的下一部
        string? selectId = curId;
        if (selectId == null || !_view.Any(r => r.Id == selectId))
            selectId = _view.Count > 0 ? _view[Math.Min(Math.Max(0, curIndex), _view.Count - 1)].Id : null;
        if (selectId != null)
            for (int i = 0; i < _view.Count; i++)
                if (_view[i].Id == selectId)
                {
                    try { _grid.CurrentCell = _grid.Rows[i].Cells[Math.Min(1, _grid.Columns.Count - 1)]; } catch { }
                    break;
                }

        // 首屏行：仍在则按 Id 找回；被删则回退到原索引位置
        int topIdx = -1;
        if (topId != null)
            for (int i = 0; i < _view.Count; i++) if (_view[i].Id == topId) { topIdx = i; break; }
        if (topIdx < 0 && _view.Count > 0) topIdx = Math.Min(top, _view.Count - 1);
        if (topIdx >= 0)
        {
            // 选中单元格可能把视图滚走，故先选行再复位首屏
            try { _grid.FirstDisplayedScrollingRowIndex = topIdx; } catch { }
        }
        _playStrip?.Invalidate();
    }

    private int CompareRows(Row a, Row b)
    {
        if (_favTopOn && a.KFav != b.KFav) return a.KFav ? -1 : 1;
        int r = _sortBy switch
        {
            "Title" => CI.Compare(a.KTitle, b.KTitle, CompareOptions.IgnoreCase),
            "Director" => CI.Compare(a.KDirector, b.KDirector, CompareOptions.IgnoreCase),
            "Actor" => CI.Compare(a.KActor, b.KActor, CompareOptions.IgnoreCase),
            "Size" => a.KSize.CompareTo(b.KSize),
            "Release" => string.Compare(a.KRelease, b.KRelease, StringComparison.Ordinal),
            "Saved" => string.Compare(a.KSaved, b.KSaved, StringComparison.Ordinal),
            _ => 0
        };
        return _sortAsc ? r : -r;
    }

    private void UpdateSortGlyph()
    {
        foreach (DataGridViewColumn c in _grid.Columns)
            c.HeaderText = c.Name switch
            {
                "Title" => "片名", "Release" => "发行日期",
                "Saved" => "保存日期", "Size" => "影片大小", "Director" => "导演",
                _ when ActorIndex(c.Name) >= 0 => ActorHeader(c.Name),
                _ => c.HeaderText
            };
        if (_grid.Columns.Contains(_sortBy))
        {
            var col = _grid.Columns[_sortBy];
            col.HeaderText += _sortAsc ? " ▲" : " ▼";
        }
    }

    private void UpdateCatButtons()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["__all"] = _allRows.Count };
        counts["__fav"] = _allRows.Count(r => r.KFav);
        counts["__uncat"] = _allRows.Count(r => r.NoCat);
        foreach (var r in _allRows) foreach (var c in r.Cats) counts[c] = counts.GetValueOrDefault(c) + 1;
        foreach (var (id, b) in _catButtons)
        {
            b.Text = _catLabels[id] + " (" + counts.GetValueOrDefault(id) + ")";
            var on = id == _curCat;
            b.BackColor = on ? Color.FromArgb(234, 241, 255) : Color.White;
            b.ForeColor = on ? Color.FromArgb(51, 112, 255) : Color.FromArgb(31, 35, 41);
            b.FlatAppearance.BorderColor = on ? Color.FromArgb(188, 211, 255) : Color.FromArgb(227, 230, 234);
        }
    }

    /* ---------------- 操作 ---------------- */
    private void PlayMovie(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        var path = S(m, "abs_path");
        if (!File.Exists(path)) { MessageBox.Show("文件不存在：\n" + path, "无法播放", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        try
        {
            var psi = string.IsNullOrWhiteSpace(_potPlayer) || !File.Exists(_potPlayer)
                ? new ProcessStartInfo(path) { UseShellExecute = true }
                : new ProcessStartInfo(_potPlayer) { Arguments = "\"" + path + "\"", UseShellExecute = true };
            Process.Start(psi);
            RecordPlay(id);   // 记录播放历史（同一部置顶，最多保留 100 条）
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "播放失败", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    /* ---------------- 播放历史 ---------------- */
    private void RecordPlay(string id)
    {
        try
        {
            var arr = LoadHistory();
            // 同一部电影只保留最新一条：先移除旧的，再插到最前
            for (int i = arr.Count - 1; i >= 0; i--)
                if (arr[i] is JsonObject oo && string.Equals(S(oo, "id"), id, StringComparison.OrdinalIgnoreCase)) arr.RemoveAt(i);
            arr.Insert(0, new JsonObject
            {
                ["id"] = id,
                ["title"] = _byId.TryGetValue(id, out var m) ? S(m, "title") : id,
                ["at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            });
            while (arr.Count > 100) arr.RemoveAt(arr.Count - 1);
            File.WriteAllText(HistoryFile, arr.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
        }
        catch { /* 历史写入失败不影响播放 */ }
    }

    private JsonArray LoadHistory()
    {
        try
        {
            if (File.Exists(HistoryFile) && JsonNode.Parse(File.ReadAllText(HistoryFile)) is JsonArray a) return a;
        }
        catch { }
        return new JsonArray();
    }

    private void ShowPlayHistory()
    {
        var arr = LoadHistory();
        if (arr.Count == 0)
        {
            MessageBox.Show("还没有播放记录。播放任意一部电影后，这里会记录下来。", "播放历史",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dlg = new HistoryForm(arr, id => PlayMovie(id));
        dlg.ShowDialog(this);
    }

    private void ShowAbout()
    {
        using var dlg = new AboutForm();
        dlg.ShowDialog(this);
    }

    private void OpenFolder(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        var path = S(m, "abs_path");
        if (!File.Exists(path)) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe") { Arguments = "/select,\"" + path + "\"", UseShellExecute = true }); }
        catch { }
    }

    /// <summary>删除影片；返回 true 表示确实删除（调用方据此关闭详情窗），取消或失败返回 false（详情窗保留）。</summary>
    private bool DeleteMovie(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return false;
        var path = S(m, "abs_path");
        var title = S(m, "title");
        bool fileExists = File.Exists(path);
        if (!fileExists)
        {
            // 硬盘上文件已不存在：警告后仅从数据库移除记录
            if (MessageBox.Show("文件不存在：" + path + "\n\n该影片文件已在硬盘上删除，是否仍从列表中移除这条记录？",
                    "文件不存在", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1) != DialogResult.Yes) return false;
        }
        else
        {
            if (MessageBox.Show($"确定把这部影片移到回收站吗？（可恢复）\n\n《{title}》\n{path}", "删除到回收站",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
        }
        try
        {
            if (fileExists) FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            _movies.Remove(m);
            _byId.Remove(id);
            SaveMovies();
            RebuildKeepView(id);   // 删除后保持排序/滚动位置/选中行，不跳回默认
            return true;
        }
        catch (Exception ex) { MessageBox.Show("删除失败：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error); return false; }
    }

    private void ToggleFav(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        var v = !B(m, "favorite");
        m["favorite"] = JsonValue.Create(v);
        m["fav_manual"] = JsonValue.Create(v);
        SaveMovies();
        BuildRows();
        UpdateCatButtons();
        RefreshData();
    }

    private void Rename(string id, string newTitle)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        m["manual_title"] = JsonValue.Create(newTitle);
        m["title"] = JsonValue.Create(newTitle);
        SaveMovies();
        BuildRows();
        RefreshData();
    }

    /// <summary>分类弹窗点「完成」时一次性提交：写回数据 + 保存 + 重建列表。点击分类过程不再逐次写盘，避免卡顿。</summary>
    private void CommitCategories(string id, IEnumerable<string> cats)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        var arr = new JsonArray();
        foreach (var c in cats) arr.Add(JsonValue.Create(c));
        m["category"] = arr;
        SaveMovies();
        BuildRows();
        UpdateCatButtons();
        RefreshData();
    }

    private void InferCategories()
    {
        if (MessageBox.Show("为所有「未分类」影片按片名/文件名关键词推断分类，并保存？\n（已有分类的影片不受影响）", "推断分类",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        int n = 0;
        foreach (var m in _movies.OfType<JsonObject>())
        {
            var has = m["category"] is JsonArray ca && ca.Count > 0;
            if (has) continue;
            var cats = InferCats(m);
            if (cats.Count == 0) continue;
            var arr = new JsonArray();
            foreach (var c in cats) arr.Add(JsonValue.Create(c));
            m["category"] = arr;
            n++;
        }
        SaveMovies();
        BuildRows();
        UpdateCatButtons();
        RefreshData();
        MessageBox.Show("已为 " + n + " 部影片推断并保存分类。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void SetPotPlayer()
    {
        var p = PromptPath(_potPlayer);
        if (string.IsNullOrWhiteSpace(p)) return;
        if (!File.Exists(p)) { MessageBox.Show("路径不存在：" + p, "设置失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        _potPlayer = p;
        try
        {
            var cfg = JsonNode.Parse(File.Exists(ConfigFile) ? File.ReadAllText(ConfigFile) : "{}")?.AsObject() ?? new JsonObject();
            cfg["potplayer"] = p;
            File.WriteAllText(ConfigFile, cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            _potTip.Text = "✅ 播放器已就绪";
        }
        catch { }
    }

    private static string PromptPath(string current)
    {
        using var dlg = new OpenFileDialog { Title = "选择 PotPlayer.exe", Filter = "PotPlayer.exe|PotPlayer.exe|所有文件|*.*", FileName = current };
        return dlg.ShowDialog() == DialogResult.OK ? dlg.FileName : "";
    }

    /* ---------------- 导入电影 ---------------- */
    /// <summary>多选视频文件 → 提取片名 → 逐部弹详情窗手工修改 → 重复需重命名才导入 → 全部完成提示。</summary>
    private void ImportMovies()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "选择要导入的电影（可多选）",
            Filter = "视频文件|*.mkv;*.mp4;*.avi;*.mov;*.wmv;*.flv;*.ts;*.rmvb;*.rm;*.webm;*.m4v|所有文件|*.*",
            Multiselect = true,
            InitialDirectory = Directory.GetParent(ProgramDir)?.FullName ?? ""
        };
        if (ofd.ShowDialog(this) != DialogResult.OK || ofd.FileNames.Length == 0) return;

        var titles = ExtractTitles(ofd.FileNames);
        int imported = 0, skipped = 0;

        for (int i = 0; i < ofd.FileNames.Length; i++)
        {
            var path = ofd.FileNames[i];
            var raw = titles.Length > i ? titles[i] : "";
            // 提取失败时回退到纯文件名（去扩展名）
            if (string.IsNullOrWhiteSpace(raw)) raw = Path.GetFileNameWithoutExtension(path);

            var obj = NewImportedMovie(path, raw);
            var id = S(obj, "id");
            _movies.Add(obj);
            _byId[id] = obj;

            // 弹详情窗 → 关闭后按「最终片名」查重；重复则询问：取消=回弹窗改名，确定=取消本部
            bool keep = false;
            while (!keep)
            {
                DetailForm? dlg = null;
                dlg = new DetailForm(obj, GENRES.Concat(REGIONS).ToArray(),
                    play: () => PlayMovie(id), folder: () => OpenFolder(id),
                    del: () => { if (DeleteMovie(id) && dlg != null && dlg.Visible) dlg.Close(); },
                    fav: () => ToggleFav(id), rename: t => Rename(id, t), catCommit: cats => CommitCategories(id, cats),
                    saved: () => ReloadKeepView(id));
                using (dlg) dlg.ShowDialog(this);

                // 用户在详情窗里点了删除（记录已移除）：本部结束，进入下一部
                if (!_byId.ContainsKey(id)) break;

                obj = _byId[id];
                var finalTitle = S(obj, "title");
                if (!LooksDuplicate(finalTitle, id)) { keep = true; break; }   // 不重复，导入本部

                var ask = MessageBox.Show(this,
                    $"电影名《{finalTitle}》与数据库中的电影名有重复，请确认是否重复导入。\n\n" +
                    "点【取消】返回详情窗口重新修改电影名；\n点【确定】取消这部电影的导入，继续下一部。",
                    "重复提醒", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (ask == DialogResult.Cancel) continue;   // 回到详情窗再改片名

                // 确定：取消本部导入并回滚
                _movies.Remove(obj);
                _byId.Remove(id);
                SaveMovies();
                break;
            }

            if (_byId.ContainsKey(id)) imported++; else skipped++;
        }

        SaveMovies();
        BuildRows();
        UpdateCatButtons();
        RefreshData();
        MessageBox.Show(this, $"导入已经完成。\n\n成功导入 {imported} 部，跳过 {skipped} 部。",
            "导入完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>批量调用 scan_movies.extract_head 提取片名（stdin 传路径 JSON，stdout 回片名 JSON）。</summary>
    private static string[] ExtractTitles(string[] files)
    {
        try
        {
            var psi = new ProcessStartInfo("python")
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true,
                StandardInputEncoding = System.Text.Encoding.UTF8,
                StandardOutputEncoding = System.Text.Encoding.UTF8
            };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add("import sys,json,os;sys.path.insert(0,sys.argv[1]);from scan_movies import extract_head;ps=json.load(sys.stdin);print(json.dumps([extract_head(os.path.basename(p)) for p in ps],ensure_ascii=False))");
            psi.ArgumentList.Add(ProgramDir);
            using var p = Process.Start(psi);
            if (p == null) return Array.Empty<string>();
            p.StandardInput.Write(JsonSerializer.Serialize(files));
            p.StandardInput.Close();
            var outp = p.StandardOutput.ReadToEnd();
            p.WaitForExit(15000);
            if (JsonNode.Parse(outp) is JsonArray arr)
                return arr.Select(x => x?.GetValue<string>() ?? "").ToArray();
        }
        catch { }
        return Array.Empty<string>();
    }

    /// <summary>片名是否与其它影片重复（忽略大小写/首尾空格，排除自身 id）。</summary>
    private bool LooksDuplicate(string title, string? exceptId = null)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        var t = title.Trim();
        return _movies.OfType<JsonObject>().Any(m =>
            !string.Equals(S(m, "id"), exceptId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(S(m, "title").Trim(), t, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>按运行时数据同结构新建一条导入记录。</summary>
    private static JsonObject NewImportedMovie(string path, string title)
    {
        var fi = new FileInfo(path);
        var movieRoot = Directory.GetParent(ProgramDir)?.FullName ?? "";
        var rel = path;
        if (!string.IsNullOrEmpty(movieRoot) && path.StartsWith(movieRoot, StringComparison.OrdinalIgnoreCase))
            rel = path.Substring(movieRoot.Length).TrimStart('\\', '/');
        return new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString("N")[..12],
            ["title"] = title,
            ["title_en"] = "", ["year"] = "", ["release_date"] = "", ["director"] = "",
            ["actors"] = new JsonArray(), ["aliases"] = new JsonArray(),
            ["confidence"] = "imported", ["reasons"] = new JsonArray(), ["status"] = "fixed",
            ["drop"] = false,
            ["file_name"] = fi.Name, ["rel_path"] = rel, ["abs_path"] = fi.FullName,
            ["ext"] = fi.Extension.TrimStart('.').ToLowerInvariant(),
            ["size"] = fi.Length, ["mtime"] = fi.LastWriteTime.ToString("yyyy-MM-dd"),
            ["category"] = new JsonArray(), ["favorite"] = false,
            ["manual_title"] = "", ["tmdb_id"] = "", ["overview"] = "",
            ["poster"] = "", ["poster_local"] = "", ["cast"] = new JsonArray(), ["crew"] = new JsonArray()
        };
    }

    private void OpenDetail(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return;

        // 打开详情时快照当前列表顺序作为「上一本/下一本」的导航序列。
        // 这样即使把当前影片改分类导致它从当前分类列表 _view 中消失，
        // 导航仍沿打开时的顺序翻页（仍停在当前分类下，原来那部的下一本信息依旧有效），
        // 不会因该片已不在 _view 而「下一本」失去响应。
        var navSeq = _view.Select(r => r.Id).ToList();
        int navPos = navSeq.IndexOf(id);   // 当前影片在快照中的位置

        // curId 随「上一本/下一本」原地切换，所有操作回调都指向当前显示的影片；弹窗不关闭、不重建。
        string curId = id;
        DetailForm? dlg = null;
        dlg = new DetailForm(m, GENRES.Concat(REGIONS).ToArray(),
            play: () => PlayMovie(curId), folder: () => OpenFolder(curId),
            del: () => { if (DeleteMovie(curId) && dlg != null && dlg.Visible) dlg.Close(); },
            fav: () => ToggleFav(curId), rename: t => Rename(curId, t), catCommit: cats => CommitCategories(curId, cats),
            saved: () => ReloadKeepView(curId),
            nav: dir =>
            {
                // 沿打开时的快照序列定位相邻影片（不依赖实时 _view，改分类移出当前列表也能继续翻页）
                if (navPos < 0 || navSeq.Count == 0) return null;
                int target = dir == "prev" ? navPos - 1 : navPos + 1;
                if (target < 0 || target >= navSeq.Count) return null;   // 到头/到尾：返回 null 让按钮保持灰
                navPos = target;                       // 推进快照中的位置
                curId = navSeq[target];
                SelectRowById(curId);                  // 同步主列表高亮/滚动（该片若已不在当前列表则无操作）
                if (!_byId.TryGetValue(curId, out var nm)) return null;
                return (nm, navPos > 0, navPos < navSeq.Count - 1);
            },
            // 清空错误信息后：写回数据并按当前分类/搜索条件重建列表，
            // 被清掉演员/导演/简介的影片会立即从当前筛选结果中消失。
            cleared: () => { SaveMovies(); RebuildKeepView(curId); });
        // 初始边界：按快照序列中的位置决定首/末本按钮是否发灰
        dlg.InitNavState(navPos > 0, navPos >= 0 && navPos < navSeq.Count - 1);
        using (dlg) dlg.ShowDialog(this);
    }

    /// <summary>把主列表选中行滚动定位到指定 Id（上一本/下一本时同步列表高亮）。</summary>
    private void SelectRowById(string id)
    {
        for (int i = 0; i < _view.Count; i++)
            if (_view[i].Id == id)
            {
                try
                {
                    _grid.CurrentCell = _grid.Rows[i].Cells[Math.Min(1, _grid.Columns.Count - 1)];
                    _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, i - 3);
                }
                catch { }
                break;
            }
    }

    /// <summary>
    /// 抓取写回后只替换被抓取那一行的数据，不重建整个列表。
    /// 这样排序、滚动位置、选中行全部原样保持——彻底避免列表"恢复默认"。
    /// </summary>
    private void ReloadKeepView(string id)
    {
        // 抓取前完整快照视图状态：选中行、首屏行、分类/搜索/排序。
        // BindingList 索引器赋值(_view[i]=fresh)会触发 ListChanged(ItemChanged)，
        // 当被替换的正是当前行时 DataGridView 绑定管理器会重置当前行/滚动位置 → 表现为"跳回默认"。
        int top = Math.Max(0, _grid.FirstDisplayedScrollingRowIndex);
        string? topId = top < _view.Count ? _view[top].Id : null;
        string? curId = (_grid.CurrentRow?.DataBoundItem as Row)?.Id;
        string cat = _curCat, kw = _keyword, scope = _searchScope, sortBy = _sortBy;
        bool sortAsc = _sortAsc;

        SaveMovies();
        if (!_byId.TryGetValue(id, out var m)) return;
        var fresh = MakeRow(m);
        if (fresh == null) return;
        // 原地替换 _allRows 和 _view 中同一 Id 的 Row 对象（不 Clear、不重排）
        for (int i = 0; i < _allRows.Count; i++)
            if (_allRows[i].Id == id) { _allRows[i] = fresh; break; }
        for (int i = 0; i < _view.Count; i++)
            if (_view[i].Id == id) { _view[i] = fresh; break; }

        // 恢复筛选/排序字段（防御性：任何中间环节改动都还原）
        _curCat = cat; _keyword = kw; _searchScope = scope; _sortBy = sortBy; _sortAsc = sortAsc;
        _grid.Refresh();
        _playStrip?.Invalidate();

        // 按 Id 恢复选中行与首屏滚动位置——用户点击电影时的状态原样保持
        if (curId != null)
            for (int i = 0; i < _view.Count; i++)
                if (_view[i].Id == curId)
                { try { _grid.CurrentCell = _grid.Rows[i].Cells[Math.Min(1, _grid.Columns.Count - 1)]; } catch { } break; }
        if (topId != null)
            for (int i = 0; i < _view.Count; i++)
                if (_view[i].Id == topId)
                { try { _grid.FirstDisplayedScrollingRowIndex = i; } catch { } break; }

        // 抓取/编辑海报等信息后 SaveMovies 已重写 data.js 并递增版本，这里必须把新版本推送给卡片墙，
        // 否则网页内存里仍是旧数据（poster_local 为空）→ 返回卡片后封面不更新。筛选状态未变，卡片位置保持。
        if (_showingCards && _cardReady) SyncCardState();
    }

    /* ---------------- 工具 ---------------- */
    private static string S(JsonObject o, params string[] keys)
    {
        foreach (var k in keys)
            if (o.TryGetPropertyValue(k, out var n) && n is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        return "";
    }
    private static bool B(JsonObject o, string k) => o.TryGetPropertyValue(k, out var n) && n is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    /// <summary>发行日期只保留 YYYY-MM-DD / YYYY，去掉括号里的地区/电影节名称。</summary>
    private static string DateOnly(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        int p = s.IndexOf('(');
        if (p < 0) p = s.IndexOf('（');
        return (p > 0 ? s[..p] : s).Trim();
    }

    private sealed class Row
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Release { get; set; } = "";
        public string Saved { get; set; } = "";
        public string Director { get; set; } = "";
        public string Actor { get; set; } = "";
        public List<string> ActorList { get; set; } = new();
        public string Size { get; set; } = "";
        public string FavText { get; set; } = "☆";
        public string PlayText { get; set; } = "▶";
        public string KTitle { get; set; } = "";
        public string KRelease { get; set; } = "";
        public string KSaved { get; set; } = "";
        public string KDirector { get; set; } = "";
        public string KActor { get; set; } = "";
        public long KSize { get; set; }
        public bool KFav { get; set; }
        public bool NoCat { get; set; }
        public List<string> Cats { get; set; } = new();
        public string NameHay { get; set; } = "";   // 片名 / 英文名 / 别名
        public string Overview { get; set; } = "";  // 简介（供将来补全后搜索）
        public string AllHay { get; set; } = "";    // 全域：片名+演员+导演+简介+文件名
    }

    /// <summary>右侧固定「播放」列：整列合并为一个大播放按钮，播放当前选中影片。</summary>
    private sealed class PlayStrip : Control
    {
        public const int ButtonAreaWidth = 92;
        public static int TotalWidth => ButtonAreaWidth + SystemInformation.VerticalScrollBarWidth;
        private static readonly Font HeadFont = new("Microsoft YaHei", 12F);
        private static readonly Font BigFont = new("Microsoft YaHei", 22F);

        private readonly DataGridView _grid;
        private readonly Action<string> _play;
        private bool _hover;

        public PlayStrip(DataGridView grid, Action<string> play)
        {
            _grid = grid;
            _play = play;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = Color.White;
            Cursor = Cursors.Hand;
        }

        private int HeaderHeight => Math.Max(24, _grid.ColumnHeadersHeight);
        // 播放列比按钮宽（含滚动条预留），两个按钮统一居中：左右留白相等、宽度同为 ButtonAreaWidth
        private int OffsetX => Math.Max(0, (Width - ButtonAreaWidth) / 2);
        private Rectangle ButtonRect => new Rectangle(OffsetX, HeaderHeight + 10,
            ButtonAreaWidth, Math.Max(0, Height - HeaderHeight - 20));

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.Clear(Color.White);
            int hh = HeaderHeight;
            var hdrBack = _grid.ColumnHeadersDefaultCellStyle.BackColor;
            if (hdrBack.IsEmpty) hdrBack = Color.FromArgb(240, 244, 249);
            int ox = OffsetX;   // 表头格与下方大按钮共用同一居中偏移，宽度相同（ButtonAreaWidth）
            using (var brush = new SolidBrush(hdrBack)) g.FillRectangle(brush, ox, 0, ButtonAreaWidth, hh);
            using (var pen = new Pen(Color.FromArgb(227, 230, 234))) g.DrawLine(pen, ox, hh - 1, ox + ButtonAreaWidth, hh - 1);
            TextRenderer.DrawText(g, "播放", HeadFont, new Rectangle(ox, 0, ButtonAreaWidth, hh),
                Color.FromArgb(64, 64, 64), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            var r = ButtonRect;
            if (r.Height < 20) return;
            ButtonRenderer.DrawButton(g, r, _hover ? PushButtonState.Hot : PushButtonState.Normal);
            var iconRect = new Rectangle(r.Left, r.Top + Math.Max(6, r.Height / 2 - 32), r.Width, 34);
            TextRenderer.DrawText(g, "▶", BigFont, iconRect, Color.FromArgb(51, 112, 255),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var textRect = new Rectangle(r.Left, iconRect.Bottom, r.Width, 26);
            TextRenderer.DrawText(g, "播放选中", F, textRect, Color.FromArgb(51, 112, 255),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = ButtonRect.Contains(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover) { _hover = false; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!ButtonRect.Contains(e.Location)) return;
            var row = _grid.CurrentRow;
            if (row == null || row.DataBoundItem is not Row data)
            {
                MessageBox.Show("请先在列表中选中一部影片。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _play(data.Id);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int step = Math.Max(1, Math.Abs(e.Delta) / 120);
            int target = Math.Max(0, _grid.FirstDisplayedScrollingRowIndex) + (e.Delta > 0 ? -step : step);
            int max = Math.Max(0, _grid.Rows.Count - _grid.DisplayedRowCount(false));
            target = Math.Clamp(target, 0, max);
            if (target < _grid.Rows.Count) _grid.FirstDisplayedScrollingRowIndex = target;
            Invalidate();
            base.OnMouseWheel(e);
        }
    }

    private sealed class FastGrid : DataGridView
    {
        public FastGrid()
        {
            DoubleBuffered = true;
            // 不要设置 AllPaintingInWmPaint：它会吞掉表头行的绘制，导致表头消失
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    /// <summary>播放历史弹窗：按最近播放倒序列出，双击/回车续播，可清空。</summary>
    private sealed class HistoryForm : Form
    {
        private readonly Action<string> _play;
        private readonly DataGridView _grid = new() { AutoGenerateColumns = false };
        private readonly JsonArray _items;

        public HistoryForm(JsonArray items, Action<string> onPlay)
        {
            _items = items;
            _play = onPlay;
            Text = "播放历史";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(860, 620);
            MinimumSize = new Size(560, 300);
            Font = F;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(14) };
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            _grid.Dock = DockStyle.Fill;
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.BackgroundColor = Color.White;
            _grid.BorderStyle = BorderStyle.None;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            // 显式表头/行高：默认高度在 12F 字体下会把标题文字裁掉、行也偏挤（与主列表一致）
            _grid.ColumnHeadersHeight = 40;
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _grid.RowTemplate.Height = 34;
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei", 12F, FontStyle.Bold);
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "序号", DataPropertyName = "No", Width = 52, ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(140, 146, 155) }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "片名", DataPropertyName = "Title", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0) }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "最近播放", DataPropertyName = "At", Width = 180, ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(100, 106, 115) }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "id", DataPropertyName = "Id", Visible = false, ReadOnly = true });
            _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) PlaySelected(); };
            _grid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; PlaySelected(); } };
            root.Controls.Add(_grid);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            var close = new Button { Text = "关闭", DialogResult = DialogResult.Cancel, AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
            var clear = new Button { Text = "清空历史", AutoSize = true, Margin = new Padding(8, 0, 0, 0), ForeColor = Color.FromArgb(216, 57, 49) };
            clear.Click += (_, _) =>
            {
                if (MessageBox.Show("确定清空全部播放历史？", "播放历史", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                {
                    try { File.WriteAllText(HistoryFile, "[]"); } catch { }
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };
            var play = new Button { Text = "▶ 继续播放", AutoSize = true, Margin = new Padding(0, 0, 0, 0) };
            play.Click += (_, _) => PlaySelected();
            bar.Controls.AddRange(new Control[] { close, clear, play });
            root.Controls.Add(bar);
            AcceptButton = play;
            CancelButton = close;

            // 填充行：_items 已是最近的在最前
            int no = 1;
            foreach (var n in _items)
            {
                if (n is not JsonObject o) continue;
                _grid.Rows.Add(no++, S(o, "title"), S(o, "at"), S(o, "id"));
            }
            if (_grid.Rows.Count > 0) _grid.CurrentCell = _grid.Rows[0].Cells[1];
        }

        // 第 4 列（隐藏的 id）存影片 id：用 Tag 方式从数据源取
        private void PlaySelected()
        {
            if (_grid.CurrentRow == null) return;
            int idx = _grid.CurrentRow.Index;
            if (idx < 0 || idx >= _items.Count) return;
            if (_items[idx] is JsonObject o)
            {
                var id = S(o, "id");
                if (!string.IsNullOrEmpty(id)) { DialogResult = DialogResult.OK; Close(); _play(id); }
            }
        }
    }

    /// <summary>关于窗口：版本信息、使用指引（功能关键词加粗）、联系分享，邮箱可点击复制。</summary>
    private sealed class AboutForm : Form
    {
        public AboutForm()
        {
            Text = "关于";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;   // 右上角标准关闭按钮，禁最大化/最小化
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            const int WIN_W = 640;   // 弹窗宽度：保证「手工录入网址」及底部开源声明整行不换行
            const int UP = 36;       // 指引文字由 4 行变 3 行后，卡片及下方整块上移量（消除底部空白）
            ClientSize = new Size(WIN_W, 424 - UP);
            Font = F;
            BackColor = Color.White;

            // 头部：图标方块 + 标题 + 版本标签 + 副标题
            // 蓝底方框已去掉：图标直接撑满 36×36，与窗体白色背景一致
            var iconBox = new Panel { Location = new Point(26, 22), Size = new Size(36, 36), BackColor = Color.White };
            try
            {
                // 关于弹窗头部图标用程序 ico（app_icon.ico），高质量缩放到 36×36 并撑满整个方框
                var appIcoPath = Path.Combine(ProgramDir, "MovieManager", "app_icon.ico");
                if (!File.Exists(appIcoPath)) appIcoPath = Path.Combine(BinDir, "app_icon.ico");
                var aboutIco = LoadIconHiQuality(appIcoPath, 36);
                if (aboutIco != null)
                {
                    iconBox.Controls.Add(new PictureBox
                    {
                        Image = aboutIco, Dock = DockStyle.Fill,
                        SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White
                    });
                }
            }
            catch { }
            Controls.Add(iconBox);

            // 标题行：固定高度普通 Panel + 绝对定位 Label。
            // 不用 FlowLayoutPanel+AutoSize：其白色背景会按内容（含 Label 的 Margin/Padding）撑高，
            // 且 WinForms 先添加的控件 Z 序靠前，会盖住下方副标题，只露出末尾几个字。
            var titleFont = new Font("Microsoft YaHei", 15F, FontStyle.Bold);
            var titleLabel = new Label
            {
                Text = "CineFolio本地电影管理软件", Font = titleFont,
                ForeColor = Color.FromArgb(31, 35, 41), AutoSize = true, Location = new Point(0, 0)
            };
            var titleRow = new Panel
            {
                Location = new Point(74, 18), Size = new Size(360, 28), BackColor = Color.White
            };
            titleRow.Controls.Add(titleLabel);
            int titleW = TextRenderer.MeasureText(titleLabel.Text, titleFont).Width;
            titleRow.Controls.Add(new Label
            {
                Text = "v1.0", Font = new Font("Microsoft YaHei", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(25, 118, 210), BackColor = Color.FromArgb(238, 246, 255),
                AutoSize = true, Padding = new Padding(6, 2, 6, 2), Location = new Point(titleW + 10, 4)
            });
            Controls.Add(titleRow);

            Controls.Add(new Label
            {
                Text = "专注本地影片整理与豆瓣资料自动刮削。",
                Font = new Font("Microsoft YaHei", 10.5F), ForeColor = Color.FromArgb(118, 126, 140),
                AutoSize = true, Location = new Point(74, 50)
            });

            // 使用指引卡片（浅灰底 + 浅边框）
            var card = new Panel { Location = new Point(24, 90), Size = new Size(WIN_W - 48, 170 - UP), BackColor = Color.FromArgb(248, 250, 252) };
            card.Paint += (_, pe) =>
            {
                using var pen = new Pen(Color.FromArgb(229, 231, 235));
                pe.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            card.Controls.Add(new Label
            {
                Text = "使用指引", Font = new Font("Microsoft YaHei", 12F, FontStyle.Bold),
                ForeColor = Color.FromArgb(25, 118, 210), AutoSize = true, Location = new Point(14, 12)
            });
            string l1 = "搜取影片信息：按片名自动搜索豆瓣并补全影片资料。";
            string l2 = "手工录入网址：自动匹配失败时，粘贴豆瓣电影页链接即可精准拉取。";
            string l3 = "删除错误信息：信息抓取有误时，支持一键清除重置。";
            var guide = new RichTextBox
            {
                Location = new Point(14, 44), Size = new Size(WIN_W - 76, 114 - UP), ReadOnly = true,
                BorderStyle = BorderStyle.None, BackColor = Color.FromArgb(248, 250, 252),
                ForeColor = Color.FromArgb(78, 89, 105), Font = new Font("Microsoft YaHei", 11F),
                ScrollBars = RichTextBoxScrollBars.None, WordWrap = true, Cursor = Cursors.Default
            };
            guide.Text = string.Join("\r\n", l1, l2, l3);
            var bold = new Font("Microsoft YaHei", 11F, FontStyle.Bold);
            // 用 IndexOf 直接定位关键词，不手算偏移：RichTextBox 会把 \r\n 规范化为单个 \n，
            // 手算 l1.Length+2 会多算 1，导致关键词首字（手/删除）漏加粗。
            void BoldKey(string key)
            {
                int start = guide.Text.IndexOf(key, StringComparison.Ordinal);
                if (start < 0) return;
                guide.Select(start, key.Length);
                guide.SelectionFont = bold;
                guide.SelectionColor = Color.FromArgb(31, 35, 41);
            }
            BoldKey("搜取影片信息");
            BoldKey("手工录入网址");
            BoldKey("删除错误信息");
            guide.Select(0, 0);
            card.Controls.Add(guide);
            Controls.Add(card);

            // 联系与分享（整体左边缘对齐上方卡片内文字 x=38，即卡片 24 + 内边距 14）
            const int shareX = 38;
            Controls.Add(new Label
            {
                Text = "联系与分享", Font = new Font("Microsoft YaHei", 12F, FontStyle.Bold),
                ForeColor = Color.FromArgb(25, 118, 210), AutoSize = true, Location = new Point(shareX, 274 - UP)
            });
            // 分隔线左端对齐 shareX，右端仍与卡片右边缘齐平
            Controls.Add(new Panel { Location = new Point(shareX, 300 - UP), Size = new Size(WIN_W - 24 - shareX, 1), BackColor = Color.FromArgb(235, 236, 239) });
            // GitHub 仓库地址：整行 LinkLabel，点击用默认浏览器打开
            const string GitHubUrl = "https://github.com/programfolder/CineFolio";
            var githubLink = new LinkLabel
            {
                Text = GitHubUrl, Font = new Font("Microsoft YaHei", 11F), AutoSize = true,
                Location = new Point(shareX, 314 - UP), LinkColor = Color.FromArgb(25, 118, 210)
            };
            githubLink.LinkClicked += (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(GitHubUrl) { UseShellExecute = true }); } catch { }
            };
            Controls.Add(githubLink);
            // 开源声明：整句用一个 LinkLabel，MIT License 设为可点击链接区（Markdown 语法在 WinForms 不解析，故不用方括号）
            var licenseText = "本项目基于 MIT License 开源，欢迎提交 Issue 或 Pull Request 共同完善。";
            var licenseLink = new LinkLabel
            {
                Text = licenseText, Font = new Font("Microsoft YaHei", 11F),
                ForeColor = Color.FromArgb(118, 126, 140), AutoSize = true, Location = new Point(shareX, 338 - UP),
                LinkColor = Color.FromArgb(25, 118, 210), VisitedLinkColor = Color.FromArgb(25, 118, 210),
                ActiveLinkColor = Color.FromArgb(25, 118, 210)
            };
            int mitAt = licenseText.IndexOf("MIT License", StringComparison.Ordinal);
            if (mitAt >= 0) licenseLink.LinkArea = new LinkArea(mitAt, "MIT License".Length);
            licenseLink.LinkClicked += (_, _) =>
            {
                var licPath = Path.Combine(ProgramDir, "LICENSE");
                if (File.Exists(licPath))
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(licPath) { UseShellExecute = true }); } catch { }
                }
            };
            Controls.Add(licenseLink);
            // 版本日期（红线处，左对齐联系与分享块）
            Controls.Add(new Label
            {
                Text = "2026.12.13", Font = new Font("Microsoft YaHei", 11F),
                ForeColor = Color.FromArgb(118, 126, 140), AutoSize = true, Location = new Point(shareX, 362 - UP)
            });

            // 底部确定按钮（点击或 Esc/Enter 均可关闭）
            var ok = new Button
            {
                Text = "确定", DialogResult = DialogResult.OK, Location = new Point(WIN_W - 24 - 78, 376 - UP),
                Size = new Size(78, 34), FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(25, 118, 210), ForeColor = Color.White,
                Font = new Font("Microsoft YaHei", 12F), Cursor = Cursors.Hand
            };
            ok.FlatAppearance.BorderSize = 0;
            Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;
        }
    }

    /// <summary>不绘制焦点框的按钮：用于纯图标按钮，点击后不出现围绕图标的方框。</summary>
    private sealed class NoFocusButton : Button
    {
        protected override bool ShowFocusCues => false;
    }
}
