using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace MovieManager;

/// <summary>原生详情弹窗：显示信息 + 播放/收藏/文件夹/删除/重命名/分类切换。</summary>
public sealed class DetailForm : Form
{
    private static readonly Font F = new("Microsoft YaHei", 12F);
    private const int ROW_BTN = 30;   // 操作按钮统一高度
    private const int LINE_H = 22;    // 微软雅黑 12F 行高（实测 Font.Height=22）
    private const int LINE_H14 = 26;  // 微软雅黑 14F 行高（简介/演职员表字体，实测约 26）
    private const int OV_H = 165 + LINE_H + 2 * LINE_H14;  // 简介框高度：在上一版基础上再增加 2 行（14F）
    private const int CAST_H = 210 - 4 * LINE_H;  // 演职员表框高度：原 210-2行，现再减 2 行
    private JsonObject _m;                            // 可替换：上一本/下一本原地切换内容
    private readonly Action _play, _folder, _del, _fav;
    private readonly Action<string> _rename;
    private readonly Action<IReadOnlyCollection<string>> _catCommit;   // 点「完成」时一次性提交全部分类（点击过程不写盘）
    private readonly Action _saved;                   // 抓取写回后通知主程序保存
    private readonly Action? _cleared;                // 清空错误信息后通知主程序重建列表（重新应用分类/搜索筛选）
    // 导航回调：传入 "prev"/"next"，返回相邻影片及边界状态；null 表示到边界或无数据
    private readonly Func<string, (JsonObject m, bool hasPrev, bool hasNext)?>? _nav;
    private readonly Label _titleLabel = new();       // 默认纯文本显示，不像输入框
    private readonly TextBox _titleBox = new();       // 仅点「重命名」后显示
    private readonly FlowLayoutPanel _titleActions = new();
    private readonly Button _btnRename = new() { Text = "✏️ 重命名" };
    private readonly Button _btnConfirm = new() { Text = "✔ 确认" };
    private readonly Button _btnCancel = new() { Text = "✖ 取消" };
    private readonly Button _btnFetch = new() { Text = "🔍 搜取影片信息" };
    private readonly Button _btnManualUrl = new() { Text = "🔗 手工录入网址" };
    private readonly PictureBox _posterBox = new()
    {
        SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(244, 246, 249),
        Dock = DockStyle.Fill, Margin = new Padding(4)
    };
    private readonly Label _directorValue = new();
    private readonly Label _actorsValue = new();
    private readonly RichTextBox _overviewBox = new() { Font = new Font("Microsoft YaHei", 14F) };
    private readonly RichTextBox _castBox = new() { Font = new Font("Microsoft YaHei", 14F) };
    // 布局容器与两个标签提升为字段：按文字内容自动撑高文本框时需要重排、重算窗口高度
    private readonly TableLayoutPanel _root = new();
    private readonly TableLayoutPanel _topWrap = new();
    private readonly Panel _catArea = new();
    private readonly Panel _bottom = new();
    private readonly Label _ovLabel = new() { Text = "简介", AutoSize = true, Font = new Font("Microsoft YaHei", 13F, FontStyle.Bold) };
    private readonly Label _castLabel = new() { Text = "演员表", AutoSize = true, Font = new Font("Microsoft YaHei", 13F, FontStyle.Bold) };
    private bool _boxesReady, _autoFitting;
    private int _lastFitWidth;
    // 导航时需要原地刷新的控件（原为构造函数局部变量，提升为字段）
    private readonly Label _subLabel = new();          // 年份·英文名·大小 副标题
    private readonly TextBox _fileNameBox = new();     // 文件名字段值
    private readonly Label _pathValue = new();         // 路径字段值
    private readonly Label _fetchStatus = new();       // 抓取结果内联提示（路径行下方，取代遮挡分类的弹窗）
    private readonly Panel _infoTop = new() { Dock = DockStyle.Top };          // 顶部信息容器（抓取状态撑高时需重算高度）
    private readonly FlowLayoutPanel _infoFields = new()                      // 字段区（含状态行，AutoSize）
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty
    };
    private readonly Button _bPrev = new() { Text = "上一本" };
    private readonly Button _bNext = new() { Text = "下一本" };
    private readonly Button _btnClearInfo = new() { Text = "删除错误信息" };
    private static Image? LoadTrashIcon()
    {
        try
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                var p = Path.Combine(dir.FullName, "MovieManager", "wwwroot", "icons", "png", "trash.png");
                if (File.Exists(p)) return Image.FromFile(p);
                dir = dir.Parent;
            }
        }
        catch { }
        return null;
    }
    private readonly Button _btnEdit = new() { Text = "✎ 编辑电影信息" };
    private readonly Button _btnConfirmEdit = new() { Text = "✔ 确定" };
    private readonly Button _btnCancelEdit = new() { Text = "✖ 取消" };
    private readonly TextBox _directorBox = new();
    private readonly TextBox _actorsBox = new();
    private readonly Label _posterHint = new()
    {
        Text = "点击海报更换", AutoSize = true, BackColor = Color.FromArgb(225, 255, 255, 255),
        ForeColor = Color.FromArgb(216, 57, 49), Visible = false
    };
    private bool _editing;                             // 是否处于「编辑电影信息」模式
    private Image? _pendingPoster;                     // 编辑模式下新选的海报（确认时才写入）
    private string? _pendingPosterPath;                // 临时海报文件（取消时删除）

    // 导航按钮图标：从程序目录 wwwroot/icons/png 取（与分类图标同一位置）
    private static Image? LoadNavIcon(string name)
    {
        try
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                var p = Path.Combine(dir.FullName, "MovieManager", "wwwroot", "icons", "png", name + ".png");
                if (File.Exists(p)) return Image.FromFile(p);
                dir = dir.Parent;
            }
        }
        catch { /* 图标缺失则退回纯文字按钮 */ }
        return null;
    }
    private Button? _playBtn;   // 抓取前把焦点挪到这里，避免按钮禁用后焦点跳到可复制文本框
    private Panel? _posterOverlay;   // 海报放大覆盖层（点海报打开，点任意处关闭）
    private readonly List<string> _currentCats = new();                 // 内嵌分类按钮的当前选择（点击只改内存，不写库）
    private readonly List<string> _originalCats = new();                // 打开/换片时的分类快照，用于判断是否真的修改
    private readonly Dictionary<string, Button> _catButtons = new(StringComparer.OrdinalIgnoreCase);
    // 地区分类互斥：一本电影只属一个地区
    private static readonly HashSet<string> REGIONS = new(StringComparer.OrdinalIgnoreCase)
        { "印度电影", "国产电影", "欧美电影", "日韩电影" };
    private bool _renaming;

    public DetailForm(JsonObject m, string[] allCats, Action play, Action folder, Action del, Action fav,
        Action<string> rename, Action<IReadOnlyCollection<string>> catCommit, Action saved,
        Func<string, (JsonObject m, bool hasPrev, bool hasNext)?>? nav = null,
        Action? cleared = null)
    {
        _m = m; _play = play; _folder = folder; _del = del; _fav = fav; _rename = rename; _catCommit = catCommit; _saved = saved;
        _nav = nav; _cleared = cleared;

        Text = "影片详情";
        StartPosition = FormStartPosition.CenterParent;
        // 初始高度；Shown 里按内容精算，使演职员表下方留白 = 左侧边距(18)，刚好装下不出滚动条
        ClientSize = new Size(980, 980);
        // 宽度固定死：最小=最大宽度，横向拖不动；高度仍按内容自适应（AutoFitBoxes 改 ClientSize.Height）
        MinimumSize = new Size(1000, 600);
        MaximumSize = new Size(1000, 2400);
        FormBorderStyle = FormBorderStyle.Sizable;
        Font = F;
        AutoScaleMode = AutoScaleMode.Dpi;

        // 三行明确布局：顶部信息(AutoSize) / 分类(固定) / 简介+演职员表(填满剩余并滚动)
        _root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            Padding = new Padding(18, 16, 18, 16)
        };
        _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 行0：顶部信息
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96F));   // 行1：分类区（类型两行 + 地区两行），固定高
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));  // 行2：简介/演职员表
        Controls.Add(_root);

        /* ------- 顶部信息：左侧海报 + 右侧文字 ------- */
        _topWrap = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 0, 0, 8) };
        _topWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 246F));   // 海报放大：列宽 190→246
        _topWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _topWrap.RowStyles.Add(new RowStyle(SizeType.AutoSize));               // 行高随右侧文字增高，主演换行不再裁掉路径
        _root.Controls.Add(_topWrap, 0, 0);
        // 海报固定 336 高、顶部对齐，不随文字区拉伸
        var posterCell = new Panel { Dock = DockStyle.Top, Height = 336, Padding = new Padding(0, 0, 14, 0) };
        posterCell.Controls.Add(_posterBox);
        _posterBox.Cursor = Cursors.Hand;
        // 普通模式：点海报放大；编辑模式：点海报选择「本地图片 / 剪贴板图片」
        _posterBox.Click += (_, _) => { if (_editing) ChoosePoster(); else TogglePosterZoom(); };
        _posterHint.Location = new Point(8, 336 - 28);
        posterCell.Controls.Add(_posterHint);
        _posterHint.BringToFront();
        _topWrap.Controls.Add(posterCell, 0, 0);
        // 文字区：高度在字段布局完后按内容显式设定（内含绝对定位控件，AutoSize 算不准）
        var top = _infoTop;
        _topWrap.Controls.Add(top, 1, 0);

        // 标题行：Dock 顶部，左侧标题 + 右侧重命名按钮（天然右对齐，随窗口缩放）
        var titleRow = new Panel { Dock = DockStyle.Top, Height = 40 };
        top.Controls.Add(titleRow);

        var titleFont = new Font("Microsoft YaHei", 18F);
        var title = Val("title");
        _titleLabel.Text = title;
        _titleLabel.Font = titleFont;
        _titleLabel.Location = new Point(0, 5);
        _titleLabel.AutoSize = true;
        _titleLabel.MaximumSize = new Size(500, 0);
        titleRow.Controls.Add(_titleLabel);

        _titleBox.Text = title;
        _titleBox.Visible = false;                 // 默认完全隐藏，只有重命名时才出现
        _titleBox.Font = titleFont;
        _titleBox.Width = 500;
        _titleBox.Location = new Point(0, 3);
        _titleBox.KeyDown += (s, e) =>
        {
            if (!_renaming) return;
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitRename(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CancelRename(); }
        };
        // 点击/操作其它按钮使标题输入框失焦时，自动退出重命名态（放弃本次未提交的改名），
        // 只有再次点「重命名」才能重新激活编辑。
        // 注意执行顺序：失焦后 BeginInvoke 回调会先于「确认/取消」按钮的 Click 执行，
        // 所以这里必须按「焦点落在哪个控件上」判断，而不能假设 Click 已把 _renaming 置 false：
        //   焦点 → 确认/取消按钮：用户是要提交/撤销，交给其 Click 处理，这里跳过；
        //   焦点 → 其它地方（分类/播放/抓取等）：取消重命名，恢复原名并隐藏输入框。
        _titleBox.Leave += (_, _) =>
        {
            if (!_renaming) return;
            BeginInvoke(() =>
            {
                if (IsDisposed || !_renaming) return;
                var focus = ActiveControl;
                if (ReferenceEquals(focus, _btnConfirm) || ReferenceEquals(focus, _btnCancel)) return;
                CancelRename();
            });
        };
        // 改名只能由「确认」或 Enter 提交、「取消」或 Esc 撤销；点击别处视为放弃本次改名
        titleRow.Controls.Add(_titleBox);

        _titleActions.AutoSize = true;
        _titleActions.FlowDirection = FlowDirection.LeftToRight;
        _titleActions.WrapContents = false;
        _titleActions.Margin = Padding.Empty;
        _titleActions.Dock = DockStyle.Right;   // 右对齐到标题行右缘（与简介框右缘同一列）
        foreach (var b in new[] { _btnRename, _btnConfirm, _btnCancel })
        {
            b.AutoSize = true;
            b.Height = ROW_BTN;
            b.Margin = new Padding(4, 5, 0, 0);
            _titleActions.Controls.Add(b);
        }
        _btnRename.Click += (_, _) => StartRename();
        _btnConfirm.Click += (_, _) => CommitRename();
        _btnCancel.Click += (_, _) => CancelRename();
        _btnConfirm.Visible = false;
        _btnCancel.Visible = false;
        titleRow.Controls.Add(_titleActions);

        int y = 40;
        _subLabel.Text = (Val("year") + (Val("title_en").Length > 0 ? " · " + Val("title_en") : "") + (SizeMB() > 0 ? " · " + SizeMB() + "MB" : "")).TrimStart(' ', '·');
        _subLabel.Location = new Point(0, y);
        _subLabel.AutoSize = true;
        _subLabel.ForeColor = Color.FromArgb(100, 106, 115);
        top.Controls.Add(_subLabel);
        y += 30;

        // 第一行按钮：固定定位，Shown/Layout 时按第二行实际位置右对齐（见 SyncOpsAlign）
        var ops = new Panel { Location = new Point(0, y), Height = 38, Width = 940, Margin = Padding.Empty };
        var bPlay = new Button { Text = "▶ 播放", AutoSize = false, Height = ROW_BTN }; bPlay.Click += (_, _) => _play(); _playBtn = bPlay;
        // 收藏按钮：与其它按钮使用相同的系统主题样式（底色一致），只在表面自绘红色星号
        var bFav = new Button { Width = 104, Height = ROW_BTN };
        bFav.Paint += (_, pe) =>
        {
            bool faved = B(_m, "favorite");
            string star = faved ? "★" : "☆", txt = faved ? "已收藏" : "收藏";
            var g = pe.Graphics;
            // 不手动填充背景，交由系统主题绘制，保证与其它按钮底色相同
            int sw = TextRenderer.MeasureText(star, bFav.Font).Width;
            int tw = TextRenderer.MeasureText(txt, bFav.Font).Width;
            int x = (bFav.Width - sw - 2 - tw) / 2, ty = (bFav.Height - bFav.Font.Height) / 2;
            TextRenderer.DrawText(g, star, bFav.Font, new Point(x, ty),
                faved ? Color.FromArgb(216, 57, 49) : Color.FromArgb(110, 116, 126));
            TextRenderer.DrawText(g, txt, bFav.Font, new Point(x + sw + 2, ty), bFav.ForeColor);
        };
        bFav.Click += (_, _) => { _fav(); bFav.Invalidate(); };
        var bFolder = new Button { Text = "📂 打开所在文件夹", AutoSize = true }; bFolder.Click += (_, _) => _folder();
        var bDel = new Button { Text = "🗑 删除到回收站", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(3, 0, 6, 0), ForeColor = Color.FromArgb(216, 57, 49) }; bDel.Click += (_, _) => _del();
        _btnManualUrl.AutoSize = true;
        _btnManualUrl.Padding = new Padding(3, 0, 6, 0);
        _btnManualUrl.ForeColor = Color.FromArgb(51, 112, 255);
        _btnManualUrl.Click += BtnManualUrl_Click;
        ops.Width = 940;   // 给足宽度，避免按钮文字被截断
        // 纵向居中于 38px 行内；横向位置由下面的 SyncOpsAlign 在布局后计算
        foreach (var b in new[] { bPlay, bFav, bFolder, bDel, _btnManualUrl })
            b.Location = new Point(0, (ops.Height - b.Height) / 2);
        ops.Controls.AddRange(new Control[] { bPlay, bFav, bFolder, bDel, _btnManualUrl });
        top.Controls.Add(ops);
        y += ops.Height + 4;

        // 抓取按钮 + 上一本/下一本（左）+ [删除错误信息][编辑电影信息]（右对齐）
        // 文字列实际宽度约 700（左侧海报列 246），不能用 940，否则右对齐按钮会被裁到窗口外
        var navRow = new Panel
        {
            Location = new Point(0, y), Height = 36, Width = 700, Margin = Padding.Empty
        };
        var navLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = 36, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty
        };
        _btnFetch.AutoSize = true;
        _btnFetch.Height = 32;
        _btnFetch.ForeColor = Color.FromArgb(51, 112, 255);
        _btnFetch.Margin = new Padding(0, 2, 12, 0);
        _btnFetch.Click += BtnFetch_Click;
        navLeft.Controls.Add(_btnFetch);

        _bPrev.AutoSize = true; _bPrev.Height = 32; _bPrev.Margin = new Padding(0, 2, 8, 0);
        _bNext.AutoSize = true; _bNext.Height = 32; _bNext.Margin = new Padding(0, 2, 8, 0);
        Image? prevIcon = LoadNavIcon("nav_prev"), nextIcon = LoadNavIcon("nav_next");
        if (prevIcon != null)
        {
            _bPrev.Image = prevIcon; _bPrev.ImageAlign = ContentAlignment.MiddleLeft;
            _bPrev.TextImageRelation = TextImageRelation.ImageBeforeText; _bPrev.Padding = new Padding(4, 0, 6, 0);
        }
        if (nextIcon != null)
        {
            _bNext.Image = nextIcon; _bNext.ImageAlign = ContentAlignment.MiddleRight;
            _bNext.TextImageRelation = TextImageRelation.TextBeforeImage; _bNext.Padding = new Padding(6, 0, 4, 0);
        }
        _bPrev.Click += (_, _) => NavTo("prev");
        _bNext.Click += (_, _) => NavTo("next");
        navLeft.Controls.AddRange(new Control[] { _bPrev, _bNext });
        navRow.Controls.Add(navLeft);

        // 右侧按钮区：普通模式 = [删除错误信息][编辑电影信息]（编辑在最右）；
        // 编辑模式隐藏这两枚，改为 [确定][取消]，占据原「删除错误信息」的位置。
        var navRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = 36, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty
        };
        foreach (var b in new[] { _btnClearInfo, _btnEdit, _btnConfirmEdit, _btnCancelEdit })
        {
            b.AutoSize = true; b.Height = 32; b.Margin = new Padding(4, 2, 0, 0);
        }
        _btnClearInfo.ForeColor = Color.FromArgb(216, 57, 49);
        // 删除错误信息按钮：文字前放垃圾桶图标
        Image? trash = LoadTrashIcon();
        if (trash != null)
        {
            _btnClearInfo.Image = new Bitmap(trash, new Size(18, 18));
            // 图标+文字整体居中，与「删除到回收站」的图文居中保持一致
            _btnClearInfo.ImageAlign = ContentAlignment.MiddleCenter;
            _btnClearInfo.TextAlign = ContentAlignment.MiddleCenter;
            _btnClearInfo.TextImageRelation = TextImageRelation.ImageBeforeText;
            _btnClearInfo.Padding = new Padding(4, 0, 4, 0);
        }
        trash?.Dispose();
        _btnClearInfo.Click += (_, _) => ClearOverview();
        _btnEdit.Click += (_, _) => StartEdit();
        _btnConfirmEdit.Click += (_, _) => EndEdit(true);
        _btnCancelEdit.Click += (_, _) => EndEdit(false);
        _btnConfirmEdit.Visible = false;
        _btnCancelEdit.Visible = false;
        navRight.Controls.AddRange(new Control[] { _btnClearInfo, _btnEdit, _btnConfirmEdit, _btnCancelEdit });
        navRow.Controls.Add(navRight);

        top.Controls.Add(navRow);
        // 导航行宽度跟随文字列：保证右侧按钮始终贴在内容右缘（与右上角重命名对齐）
        // 同时把第一行按钮与第二行对齐（见 SyncOpsAlign）
        void SyncNavWidth()
        {
            if (navRow.Width != top.ClientSize.Width) navRow.Width = top.ClientSize.Width;
            SyncOpsAlign();
        }

        // 第一行按钮与第二行成对对齐（大小 + 位置完全一致）：
        //   手工录入网址 ≡ 编辑电影信息
        //   删除到回收站 ≡ 删除错误信息
        // 第二行是基准（在 navRight 里右对齐排布），第一行直接复制第二行的宽度与左边缘，
        // 因此两对按钮的左/右边缘都重合，间隔也自然与第二行一致（Margin.Left=4）。
        // 打开所在文件夹 ↔ 下一本（右对齐）；播放按钮加宽填充左侧空隙；第二行本身不变。
        void SyncOpsAlign()
        {
            // 取控件左/右边缘相对 top 容器的 x 坐标（沿父链累加，不依赖句柄）
            static int LeftInTop(Control c, Control outer)
            {
                int x = c.Left;
                for (var p = c.Parent; p != null && p != outer; p = p.Parent) x += p.Left;
                return x;
            }
            static int RightInTop(Control c, Control outer)
            {
                int x = c.Right;
                for (var p = c.Parent; p != null && p != outer; p = p.Parent) x += p.Left;
                return x;
            }

            // 宽度取两按钮中较大者，保证两边文字/图标都放得下
            int delW = Math.Max(_btnClearInfo.Width, bDel.Width);
            int editW = Math.Max(_btnEdit.Width, _btnManualUrl.Width);
            // 第二行先定宽（先删除错误信息、再编辑电影信息，避免读取左边缘时相互干扰）
            _btnClearInfo.Width = delW;
            _btnEdit.Width = editW;

            // 第一行复制第二行的宽度和左边缘 → 两对按钮完全重合
            // 基准用 navRight 的右边缘（Dock=Right 时恒定），不用 _btnClearInfo/_btnEdit 的 Left：
            // 编辑模式下这两枚会隐藏、navRight 变窄导致 Left 右移，第一行按钮会跟着跑出可视区（消失/错位）。
            int navRightEdge = RightInTop(navRight, top);
            bDel.Width = delW;
            bDel.Left = navRightEdge - editW - 4 - delW;   // ≡ 非编辑模式下 _btnClearInfo.Left
            _btnManualUrl.Width = editW;
            _btnManualUrl.Left = navRightEdge - editW;      // ≡ 非编辑模式下 _btnEdit.Left

            // 打开所在文件夹仍与下一本右对齐
            int nextRight = RightInTop(_bNext, top);
            bFolder.Left = nextRight - bFolder.Width;

            // 已收藏紧跟「打开所在文件夹」左侧，播放从最左填充到已收藏之前
            bFav.Left = bFolder.Left - bFav.Width - 6;
            bPlay.Left = 0;
            bPlay.Width = Math.Max(60, bFav.Left - 6);
        }
        top.Layout += (_, _) => SyncNavWidth();
        Shown += (_, _) => SyncNavWidth();
        y += navRow.Height + 4;

        // 字段区改为纵向 Flow：主演一行放不下时自动换行，导演/主演两行高度随内容自适应
        var fields = _infoFields;
        fields.Location = new Point(0, y - 4);
        var dirRow = FieldRow("导演", Val("director"), _directorValue);
        _directorBox.Width = 628; _directorBox.Margin = new Padding(0, 4, 0, 0);
        _directorBox.BorderStyle = BorderStyle.FixedSingle; _directorBox.Visible = false;
        dirRow.Controls.Add(_directorBox);
        fields.Controls.Add(dirRow);
        var actRow = FieldRow("主演", ActorsText(), _actorsValue);
        _actorsBox.Width = 628; _actorsBox.Margin = new Padding(0, 4, 0, 0);
        _actorsBox.BorderStyle = BorderStyle.FixedSingle; _actorsBox.Visible = false;
        actRow.Controls.Add(_actorsBox);
        fields.Controls.Add(actRow);
        // 文件名：只读文本框常驻，底色与弹窗背景一致、无边框，鼠标点选即可复制，不突兀
        _fileNameBox.Text = Val("file_name");
        fields.Controls.Add(FieldRowCopy("文件名", _fileNameBox));
        fields.Controls.Add(FieldRow("路径", AbsDir(), _pathValue));
        // 抓取结果内联提示行：占固定高度但不撑高窗口（默认空、透明），显示在路径下方这块留白区
        _fetchStatus.AutoSize = false;
        _fetchStatus.Size = new Size(628, 0);   // 初始无内容：高度 0，不占版面
        _fetchStatus.Margin = new Padding(0, 2, 0, 0);
        _fetchStatus.Font = new Font("Microsoft YaHei", 11F);
        _fetchStatus.ForeColor = Color.FromArgb(51, 112, 255);
        _fetchStatus.Padding = new Padding(4, 4, 4, 4);
        fields.Controls.Add(_fetchStatus);
        top.Controls.Add(fields);
        // 文字区高度 = 字段实际底部（主演换行会撑高）+ 余量；至少与海报 336 齐平
        top.Height = Math.Max(336, fields.Bottom + 8);

        /* ------- 分类区：两行按钮（第一行类型、第二行地区），点击即时高亮，关闭/翻页才写库 ------- */
        _catArea = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 2, 0, 2) };
        _root.Controls.Add(_catArea, 0, 1);
        if (_m["category"] is JsonArray ca)
            _currentCats.AddRange(ca.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0));
        _originalCats.AddRange(_currentCats);   // 记录原始值：关闭/翻页时据此判断是否有修改
        BuildCatButtons(allCats);

        /* ------- 简介 / 演职员表：高度随内容自动撑开，窗口同步跟随 ------- */
        _bottom = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(0, 8, 0, 0) };
        _root.Controls.Add(_bottom, 0, 2);

        int by = 0;
        _ovLabel.Location = new Point(0, by);
        _bottom.Controls.Add(_ovLabel);
        by += 28;
        var overview = Val("overview");
        SetBoxText(_overviewBox, string.IsNullOrWhiteSpace(overview) ? "暂无简介（点上方「搜取影片信息」自动补全），或手工录入豆瓣网址" : CompactBlankLines(overview));
        _overviewBox.Location = new Point(0, by);
        _overviewBox.Size = new Size(940, OV_H);      // 初始高度；显示后按文字内容自动撑高
        _overviewBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _overviewBox.DetectUrls = false;
        _overviewBox.ReadOnly = true;
        _overviewBox.ScrollBars = RichTextBoxScrollBars.None;
        _overviewBox.BorderStyle = BorderStyle.None;
        _overviewBox.BackColor = this.BackColor;
        _overviewBox.ForeColor = string.IsNullOrWhiteSpace(overview) ? Color.FromArgb(100, 106, 115) : Color.FromArgb(74, 81, 88);
        _bottom.Controls.Add(_overviewBox);
        by += OV_H + 16;

        _castLabel.Location = new Point(0, by);
        _bottom.Controls.Add(_castLabel);
        by += 28;
        var castText = BuildCastText();
        SetBoxText(_castBox, CompactBlankLines(castText));
        _castBox.Location = new Point(0, by);
        _castBox.Size = new Size(940, CAST_H);        // 初始高度；显示后按文字内容自动撑高
        _castBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _castBox.DetectUrls = false;
        _castBox.ReadOnly = true;
        _castBox.ScrollBars = RichTextBoxScrollBars.None;
        _castBox.BorderStyle = BorderStyle.None;
        _castBox.BackColor = this.BackColor;
        _castBox.ForeColor = castText.StartsWith("暂无") ? Color.FromArgb(100, 106, 115) : Color.FromArgb(74, 81, 88);
        _bottom.Controls.Add(_castBox);

        LoadPoster();

        // 打开详情时焦点放在播放按钮，标题框保持只读、不选文本
        Shown += (_, _) =>
        {
            _titleBox.SelectionStart = 0;
            _titleBox.SelectionLength = 0;
            AutoFitBoxes();   // 按实际文字行数撑高两个框，并让窗口高度跟随内容
            _boxesReady = true;
            SyncNavWidth();   // 最终布局完成后再对齐一次第一行按钮（Dock 布局此时已确定）
            bPlay.Focus();
        };
        // 关闭详情窗时：分类若有改动则写库（无改动不动数据库）
        FormClosing += (_, _) => CommitCatsIfChanged();
    }

    /// <summary>窗口宽度变化会改变折行，重新按内容撑高文本框（高度由用户拖动时不干预）。</summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_boxesReady && !_autoFitting && ClientSize.Width != _lastFitWidth) AutoFitBoxes();
    }

    /// <summary>按文字实际占高撑开简介/演职员表（无内部滚动条），并把窗口高度调到刚好装下。</summary>
    private void AutoFitBoxes()
    {
        if (!_overviewBox.IsHandleCreated || !_castBox.IsHandleCreated) return;
        _autoFitting = true;
        try
        {
            ApplyLineSpacing(_overviewBox);
            ApplyLineSpacing(_castBox);
            int ovH = MeasureBoxContentHeight(_overviewBox);
            int castH = MeasureBoxContentHeight(_castBox);
            // 简介可编辑：编辑态保留垂直滚动条并给足最小高度；演员表只读，始终按内容自适应、无滚动条
            _overviewBox.ScrollBars = _editing ? RichTextBoxScrollBars.Vertical : RichTextBoxScrollBars.None;
            _castBox.ScrollBars = RichTextBoxScrollBars.None;
            _overviewBox.Height = _editing ? Math.Max(ovH, 160) : ovH;
            _castLabel.Top = _overviewBox.Bottom + 16;
            _castBox.Top = _castLabel.Top + 28;
            _castBox.Height = castH;
            _lastFitWidth = ClientSize.Width;

            // 窗口高度 = 顶部信息 + 分类 + 简介/演职员表实际高度 + 底部留白，上限为屏幕工作区
            int contentBottomY = _root.Padding.Top + _topWrap.Height + _catArea.Height + _bottom.Padding.Top + _castBox.Bottom;
            int needClientH = contentBottomY + _root.Padding.Bottom + 12;
            int maxH = Math.Max(600, Screen.FromControl(this).WorkingArea.Height - 40);
            needClientH = Math.Max(560, Math.Min(needClientH, maxH));
            if (ClientSize.Height != needClientH) ClientSize = new Size(ClientSize.Width, needClientH);
        }
        finally { _autoFitting = false; }
    }

    /// <summary>量出 RichTextBox 在当前宽度、1.2 倍行距下文字实际占用的高度（含折行）。</summary>
    private static int MeasureBoxContentHeight(RichTextBox box)
    {
        int lineH = (int)Math.Ceiling(TextRenderer.MeasureText(box.CreateGraphics(), "字", box.Font).Height * 1.2);
        int minH = lineH * 2 + 8;
        try
        {
            var oldScroll = box.ScrollBars;
            int oldH = box.Height;
            box.ScrollBars = RichTextBoxScrollBars.None;
            box.Height = 4000;   // 临时撑高，让 RichTextBox 按真实宽度完整排版（不含内部滚动）
            var p = box.GetPositionFromCharIndex(box.TextLength);
            int need = p.Y + lineH + 10;
            box.Height = oldH;
            box.ScrollBars = oldScroll;
            return Math.Max(minH, need);
        }
        catch
        {
            using var g = box.CreateGraphics();
            int contentW = Math.Max(60, box.ClientSize.Width - 16);
            int lines = 0;
            foreach (var raw in box.Text.Split('\n'))
                lines += Math.Max(1, (int)Math.Ceiling(TextRenderer.MeasureText(g, raw, box.Font).Width / (double)contentW));
            return Math.Max(minH, lines * lineH + 12);
        }
    }

    /// <summary>把连续空行压成单个换行：段落间不能夹空行，否则行距看起来翻倍（约 2 倍）。</summary>
    private static string CompactBlankLines(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        var normalized = s.Replace("\r\n", "\n").Replace('\r', '\n');
        var kept = new List<string>();
        foreach (var line in normalized.Split('\n'))
            if (line.Trim().Length > 0) kept.Add(line);   // 丢弃空行，保留行内原样内容
        return string.Join("\r\n", kept);
    }

    /* ---------- 1.2 倍行距（RichTextBox 段落格式，240=单倍，288=1.2 倍） ---------- */
    private const int EM_SETPARAFORMAT = 0x0449;
    private const uint PFM_LINESPACING = 0x00000100;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct PARAFORMAT2
    {
        public int cbSize;
        public uint dwMask;
        public short wNumbering, wReserved;
        public int dxStartIndent, dxRightIndent, dxOffset;
        public short wAlignment, cTabCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public int[] rgxTabs;
        public int dySpaceBefore, dySpaceAfter, dyLineSpacing;
        public short sStyle;
        public byte bLineSpacingRule;
        public byte bOutlineLevel;
        public short wGrammatic, wShadingWeight, wShadingStyle, wNumberingStart, wNumberingStyle, wNumberingTab, wBorderSpace, wBorderWidth, wBorders;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref PARAFORMAT2 lParam);

    /// <summary>给 RichTextBox 全文应用 1.2 倍行距（设置 Text 后需重新应用）。</summary>
    private static void ApplyLineSpacing(RichTextBox box)
    {
        try
        {
            if (!box.IsHandleCreated) return;
            box.SelectAll();
            var pf = new PARAFORMAT2
            {
                cbSize = Marshal.SizeOf(typeof(PARAFORMAT2)),
                dwMask = PFM_LINESPACING,
                bLineSpacingRule = 5,   // 5 = 倍数行距
                dyLineSpacing = 288     // 240 × 1.2
            };
            SendMessage(box.Handle, EM_SETPARAFORMAT, IntPtr.Zero, ref pf);
            box.SelectionStart = 0;
            box.SelectionLength = 0;
        }
        catch { }
    }

    /// <summary>设置文本并立即应用 1.2 倍行距。</summary>
    private static void SetBoxText(RichTextBox box, string text)
    {
        box.Text = text;
        ApplyLineSpacing(box);
    }

    /// <summary>点击海报弹出放大层；再点海报或其它任意处关闭。</summary>
    private void TogglePosterZoom()
    {
        if (_posterOverlay != null) { ClosePosterZoom(); return; }
        if (_posterBox.Image == null) return;   // 无海报时不弹

        var overlay = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(225, 20, 20, 20),
            Cursor = Cursors.Hand
        };
        // 放大海报：按窗口高度自适应，最大不超过客户区，保持图片比例
        int maxH = Math.Max(200, ClientSize.Height - 80);
        int maxW = Math.Max(200, ClientSize.Width - 80);
        var img = _posterBox.Image;
        int w = img.Width, h = img.Height;
        double scale = Math.Min((double)maxW / w, (double)maxH / h);
        w = Math.Max(1, (int)(w * scale));
        h = Math.Max(1, (int)(h * scale));
        var big = new PictureBox
        {
            Image = img, SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(w, h),
            Location = new Point((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2),
            BackColor = Color.White, Cursor = Cursors.Hand
        };
        // 点放大海报或遮罩任意处都关闭
        big.Click += (_, _) => ClosePosterZoom();
        overlay.Click += (_, _) => ClosePosterZoom();
        overlay.Controls.Add(big);
        Controls.Add(overlay);
        overlay.BringToFront();
        _posterOverlay = overlay;
        big.Focus();
    }

    private void ClosePosterZoom()
    {
        if (_posterOverlay == null) return;
        Controls.Remove(_posterOverlay);
        _posterOverlay.Dispose();
        _posterOverlay = null;
    }

    private void LoadPoster()
    {
        try
        {
            var local = Val("poster_local");
            if (string.IsNullOrWhiteSpace(local)) { _posterBox.Image = null; return; }
            var bin = AppDomain.CurrentDomain.BaseDirectory;
            var dir = new DirectoryInfo(bin);
            while (dir != null)
            {
                var p = Path.Combine(dir.FullName, "data", "posters", local);
                if (File.Exists(p))
                {
                    // 用副本加载，避免句柄随流关闭失效
                    using var fs = new FileStream(p, FileMode.Open, FileAccess.Read);
                    using var tmp = Image.FromStream(fs);
                    _posterBox.Image = new Bitmap(tmp);
                    return;
                }
                dir = dir.Parent;
            }
            _posterBox.Image = null;
        }
        catch { _posterBox.Image = null; }
    }

    /// <summary>构建内嵌分类按钮：左侧类型两行各 8 个，右侧地区 2×2（互斥 4 选 1）与重命名右对齐。点击只改内存高亮。</summary>
    private void BuildCatButtons(string[] allCats)
    {
        // 两列布局：左列类型（占满剩余宽度），右列地区（固定宽、整体右对齐）
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            Margin = Padding.Empty, Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));   // 左：类型
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240F));  // 右：地区 2×2（4字文本需加宽）
        _catArea.Controls.Add(layout);

        var typeFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true, AutoScroll = false, Margin = Padding.Empty, Padding = Padding.Empty
        };
        // 地区 2×2 网格：两列均分右列宽度、按钮撑满格子，右缘严格贴内容右缘（与重命名右对齐）
        var regionGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = 84, ColumnCount = 2, RowCount = 2,
            Margin = Padding.Empty, Padding = Padding.Empty
        };
        regionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        regionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        regionGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        regionGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        layout.Controls.Add(typeFlow, 0, 0);
        layout.Controls.Add(regionGrid, 1, 0);

        // 字体与导演/主演等字段行一致（F = 微软雅黑 12F）
        const int perRow = 8;            // 16 个类型：两行各 8 个
        int typeCount = 0, regionCount = 0;
        foreach (var c in allCats.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool isRegion = REGIONS.Contains(c);
            var b = new Button
            {
                Text = c, FlatStyle = FlatStyle.Flat,
                Font = F,
                // 类型按钮固定高度 38（与地区按钮每格实际高度 84÷2−4=38 一致），宽度固定 66 保证 3 字分类完整显示；地区按钮 Dock=Fill 撑满格子
                AutoSize = false,
                Width = 66,
                Height = 38,
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(3, 2, 3, 2), Padding = new Padding(6, 0, 6, 0)
            };
            if (isRegion) b.Dock = DockStyle.Fill;   // 地区按钮撑满网格格子（Dock 会覆盖上面的 Width/Height）
            b.FlatAppearance.BorderColor = Color.FromArgb(227, 230, 234);

            ApplyCatBtn(b, _currentCats.Contains(c, StringComparer.OrdinalIgnoreCase));
            b.Click += (_, _) =>
            {
                bool now = !_currentCats.Contains(c, StringComparer.OrdinalIgnoreCase);
                if (isRegion)
                {
                    // 地区互斥：清掉其它地区值与高亮
                    foreach (var r in REGIONS)
                        if (!string.Equals(r, c, StringComparison.OrdinalIgnoreCase))
                            _currentCats.RemoveAll(x => string.Equals(x, r, StringComparison.OrdinalIgnoreCase));
                    foreach (var kv in _catButtons)
                        if (REGIONS.Contains(kv.Key) && !string.Equals(kv.Key, c, StringComparison.OrdinalIgnoreCase))
                            ApplyCatBtn(kv.Value, false);
                }
                if (now) _currentCats.Add(c);
                else _currentCats.RemoveAll(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase));
                ApplyCatBtn(b, now);
            };
            _catButtons[c] = b;
            if (isRegion)
            {
                // 印度/国产 → 第一行，欧美/日韩 → 第二行
                regionGrid.Controls.Add(b, regionCount % 2, regionCount / 2);
                regionCount++;
            }
            else
            {
                typeFlow.Controls.Add(b);
                typeCount++;
                if (typeCount == perRow) typeFlow.SetFlowBreak(b, true);   // 第 8 个后断行 → 两行各 8
            }
        }
    }

    private static void ApplyCatBtn(Button b, bool on)
    {
        b.BackColor = on ? Color.FromArgb(51, 112, 255) : Color.White;
        b.ForeColor = on ? Color.White : Color.FromArgb(31, 35, 41);
    }

    /// <summary>按当前选择刷新所有分类按钮高亮（换片时调用）。</summary>
    private void RefreshCatHighlight()
    {
        foreach (var kv in _catButtons)
            ApplyCatBtn(kv.Value, _currentCats.Contains(kv.Key, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>分类是否有变化（忽略顺序与大小写）。</summary>
    private bool CatsChanged()
    {
        if (_currentCats.Count != _originalCats.Count) return true;
        var a = new HashSet<string>(_currentCats, StringComparer.OrdinalIgnoreCase);
        var b = new HashSet<string>(_originalCats, StringComparer.OrdinalIgnoreCase);
        return !a.SetEquals(b);
    }

    /// <summary>关闭详情窗 / 上一本下一本切换前调用：仅在分类真的改动时才写库，否则不动数据库。</summary>
    private void CommitCatsIfChanged()
    {
        if (!CatsChanged()) return;
        var arr = new JsonArray();
        foreach (var c in _currentCats) arr.Add(JsonValue.Create(c));
        _m["category"] = arr;                 // 与列表共用同一 JsonObject
        _catCommit(_currentCats);             // 一次性写盘 + 重建列表
        _originalCats.Clear();
        _originalCats.AddRange(_currentCats);
    }

    private string BuildCastText()
    {
        var lines = new List<string>();
        var director = Val("director");   // 仅用于过滤 crew 里的同名导演，不再单独显示（上方字段区已有导演行）
        var mainActors = ActorsFrom(_m);
        if (mainActors.Count > 0) lines.Add("主演：" + string.Join(" / ", mainActors));
        if (_m["crew"] is JsonArray crew)
        {
            // 导演字段可能是 "李俊 / 韦廉" 这类多人格式，拆开逐一比对，过滤掉与导演重复的职员
            var dirNames = director.Split(new[] { '/', '、', '，', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim()).Where(s => s.Length > 0).ToHashSet();
            var others = crew.Select(x => x is JsonObject o
                    ? (ValOf(o, "name"), ValOf(o, "job", "department", "role"))
                    : (x?.GetValue<string>() ?? "", ""))
                .Where(x => x.Item1.Length > 0 && !dirNames.Contains(x.Item1.Trim()))
                .Select(x => x.Item2.Length > 0 ? x.Item1 + "（" + x.Item2 + "）" : x.Item1)
                .ToList();
            if (others.Count > 0) lines.Add("职员：" + string.Join(" / ", others));
        }
        return lines.Count > 0 ? string.Join(Environment.NewLine, lines) : "暂无演员信息（可运行资料补全脚本后显示）";
    }

    private static List<string> ActorsFrom(JsonObject m)
    {
        var arr = m["actors"] as JsonArray ?? m["cast"] as JsonArray;
        return arr == null ? new List<string>()
            : arr.Select(x => x is JsonObject o ? ValOf(o, "name") : x?.GetValue<string>() ?? "")
                .Where(x => x.Length > 0).ToList();
    }

    private void StartRename()
    {
        if (_editing) EndEdit(false);   // 改片名前先退出编辑
        if (_renaming) return;
        _renaming = true;
        _titleBox.Text = _titleLabel.Text;
        _titleLabel.Visible = false;
        _titleBox.Visible = true;
        _titleBox.ReadOnly = false;
        _btnRename.Visible = false;
        _btnConfirm.Visible = true;
        _btnCancel.Visible = true;
        _titleBox.Focus();
        _titleBox.SelectAll();
    }

    private void EndRename(string text)
    {
        _renaming = false;
        _titleLabel.Text = text;
        _titleBox.Text = text;
        _titleBox.Visible = false;
        _titleLabel.Visible = true;
        _btnRename.Visible = true;
        _btnConfirm.Visible = false;
        _btnCancel.Visible = false;
        ActiveControl = null;
    }

    private void CancelRename() => EndRename(Val("title"));

    private void CommitRename()
    {
        if (!_renaming) return;
        var v = _titleBox.Text.Trim();
        if (v.Length == 0 || v == Val("title")) { EndRename(Val("title")); return; }
        EndRename(v);
        _rename(v);
        Text = "影片详情 · 已改名";
    }

    private Control FieldRow(string label, string value, Label? valueRef = null)
    {
        var p = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight, WrapContents = true,
            AutoSize = true, Width = 700, Margin = new Padding(0, 2, 0, 2)
        };
        p.Controls.Add(new Label { Text = label, Width = 60, ForeColor = Color.FromArgb(100, 106, 115), Margin = new Padding(0, 4, 6, 0) });
        var vl = valueRef ?? new Label();
        vl.Text = value;
        vl.AutoSize = true;
        vl.MaximumSize = new Size(628, 0);   // 限宽不限高 → 放不下自动换行，行高随行数增长
        vl.Margin = new Padding(0, 4, 0, 0);
        if (vl.Parent == null) p.Controls.Add(vl);
        return p;
    }

    /// <summary>
    /// 文件名行：只读 TextBox 常驻（鼠标点选即可复制），底色与弹窗背景一致且无边框，
    /// 视觉上和普通文字一样不突兀；TabStop=false 保证只有主动点击才聚焦，抓取时焦点不会掉进来。
    /// </summary>
    private Control FieldRowCopy(string label, TextBox tb)
    {
        var p = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight, WrapContents = true,
            AutoSize = true, Width = 700, Margin = new Padding(0, 2, 0, 2)
        };
        p.Controls.Add(new Label { Text = label, Width = 60, ForeColor = Color.FromArgb(100, 106, 115), Margin = new Padding(0, 4, 6, 0) });
        tb.ReadOnly = true; tb.BorderStyle = BorderStyle.None;
        tb.BackColor = this.BackColor; tb.ForeColor = Color.FromArgb(74, 81, 88);   // 与弹窗底色一致
        tb.Cursor = Cursors.IBeam; tb.Multiline = false;
        tb.Width = 628; tb.Margin = new Padding(0, 4, 0, 0);
        tb.TabStop = false;   // 不参与 Tab 聚焦，只有主动点击才获取焦点
        p.Controls.Add(tb);
        return p;
    }

    /// <summary>主演行文本：取前 5 位，用 / 分隔。</summary>
    private string ActorsText() => _m["actors"] is JsonArray aa
        ? string.Join(" / ", aa.Take(5).Select(x => x is JsonObject o ? ValOf(o, "name") : x?.GetValue<string>() ?? ""))
        : "";

    private async void BtnFetch_Click(object? sender, EventArgs e)
    {
        if (_editing) EndEdit(false);   // 抓取前先退出编辑，避免字段被覆盖
        // 先移走焦点再禁用按钮，否则焦点会掉进只读文本框并全选文字
        _playBtn?.Focus();
        var title = Val("title");
        _btnFetch.Enabled = false;
        _btnFetch.Text = "抓取中…";
        Cursor = Cursors.WaitCursor;
        try
        {
            var fix = new Dictionary<string, string>
            {
                ["哈利·波特2：密室"] = "哈利波特与密室",
                ["忌日快乐 重复再生被谋杀"] = "忌日快乐",
            };
            var r = await DoubanFetcher.FetchAsync(title, Val("title_en"), Val("year"), Val("id"), fix);
            ApplyFetchResult(r);
        }
        finally
        {
            _btnFetch.Enabled = true;
            _btnFetch.Text = "🔍 搜取影片信息";
            Cursor = Cursors.Default;
        }
    }

    /// <summary>把抓取结果写回当前影片：只填空字段，不覆盖已有数据；JsonNode 不能重复挂父节点，先解析副本。</summary>
    private void ApplyFetchResult(DoubanFetcher.Result r)
    {
        if (!r.Ok) { ShowFetchStatus(r.Message, false); return; }
        foreach (var kv in r.Fields)
        {
            var old = _m[kv.Key];
            bool empty = old == null || old is JsonValue jv && jv.TryGetValue<string>(out var s) && s.Length == 0
                         || old is JsonArray ja && ja.Count == 0;
            if (!empty) continue;
            _m[kv.Key] = kv.Value is JsonNode jn
                ? JsonNode.Parse(jn.ToJsonString())
                : JsonValue.Create(kv.Value?.ToString() ?? "");
        }
        RefreshFields();
        _saved();   // 通知主程序写回 movies.json
        ShowFetchStatus(r.Message + "\n（海报已下载，卡片视图可见）", true);
    }

    /// <summary>把抓取结果写进路径下方的内联状态行（不弹窗、不挡分类按钮）；自动折行，约 8 秒后淡隐。</summary>
    private void ShowFetchStatus(string text, bool ok)
    {
        _fetchStatus.Text = (ok ? "" : "⚠ ") + text.Replace("\r", " ").Replace("\n", "   ");
        _fetchStatus.ForeColor = ok ? Color.FromArgb(51, 112, 255) : Color.FromArgb(216, 57, 49);
        AutoFitStatusHeight();
        AutoFitBoxes();   // 状态行撑高后重算窗口高度，避免压到分类区
    }

    /// <summary>按文字折行设置状态行高度（有限折行，避免撑破布局）。</summary>
    private void AutoFitStatusHeight()
    {
        if (string.IsNullOrEmpty(_fetchStatus.Text)) { _fetchStatus.Height = 0; return; }
        using var g = _fetchStatus.CreateGraphics();
        var sz = TextRenderer.MeasureText(g, _fetchStatus.Text, _fetchStatus.Font,
            new Size(_fetchStatus.Width - 8, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        _fetchStatus.Height = Math.Min(88, Math.Max(30, sz.Height + 10));
        SyncInfoTopHeight();
    }

    /// <summary>状态行高度变化后重算顶部信息容器高度，保证分类区不被压住。</summary>
    private void SyncInfoTopHeight()
    {
        _infoTop.Height = Math.Max(336, _infoFields.Bottom + 8);
    }

    /// <summary>手工录入豆瓣网址：粘贴网址后跳过片名匹配，直接按该片的 id 抓取。</summary>
    private async void BtnManualUrl_Click(object? sender, EventArgs e)
    {
        if (_editing) EndEdit(false);
        string? url = UrlInputDialog.Ask(this, Val("title"));
        if (url == null) return;                       // 用户取消

        _playBtn?.Focus();
        _btnManualUrl.Enabled = false;
        _btnManualUrl.Text = "抓取中…";
        Cursor = Cursors.WaitCursor;
        try
        {
            var r = await DoubanFetcher.FetchByUrlAsync(url, Val("id"));
            ApplyFetchResult(r);
        }
        finally
        {
            _btnManualUrl.Enabled = true;
            _btnManualUrl.Text = "🔗 手工录入网址";
            Cursor = Cursors.Default;
        }
    }

    /// <summary>初始化导航按钮可用状态（首本无上一本、末本无下一本 → 发灰）。</summary>
    public void InitNavState(bool hasPrev, bool hasNext)
    {
        _bPrev.Enabled = hasPrev;
        _bNext.Enabled = hasNext;
    }

    /// <summary>上一本/下一本：向主窗口取相邻影片数据，原地替换弹窗内容（不关闭、不重建窗体，避免闪动）。</summary>
    private void NavTo(string dir)
    {
        if (_editing) EndEdit(false);   // 翻页前取消编辑
        CommitCatsIfChanged();          // 切换前：若当前片分类有改动，先写库
        var next = _nav?.Invoke(dir);
        if (next == null) return;
        var (m, hasPrev, hasNext) = next.Value;
        LoadMovie(m, hasPrev, hasNext);
    }

    /// <summary>原地加载另一部影片：只替换各控件内容，窗体本身保持打开。</summary>
    private void LoadMovie(JsonObject m, bool hasPrev, bool hasNext)
    {
        _m = m;
        Text = "影片详情";
        if (_renaming) EndRename(Val("title"));   // 若正在改名，先退出编辑态再换片
        _titleLabel.Text = Val("title");
        _titleBox.Text = Val("title");
        _subLabel.Text = (Val("year") + (Val("title_en").Length > 0 ? " · " + Val("title_en") : "") + (SizeMB() > 0 ? " · " + SizeMB() + "MB" : "")).TrimStart(' ', '·');
        _directorValue.Text = Val("director");
        _actorsValue.Text = ActorsText();
        _fileNameBox.Text = Val("file_name");
        _pathValue.Text = AbsDir();
        _fetchStatus.Text = ""; _fetchStatus.Height = 0;   // 换片清空上一步的抓取提示
        SyncInfoTopHeight();
        _currentCats.Clear();
        if (m["category"] is JsonArray ca)
            _currentCats.AddRange(ca.Select(x => x?.GetValue<string>() ?? "").Where(x => x.Length > 0));
        _originalCats.Clear();
        _originalCats.AddRange(_currentCats);
        RefreshCatHighlight();
        var overview = Val("overview");
        SetBoxText(_overviewBox, string.IsNullOrWhiteSpace(overview) ? "暂无简介（点上方「搜取影片信息」自动补全），或手工录入豆瓣网址" : CompactBlankLines(overview));
        _overviewBox.ForeColor = string.IsNullOrWhiteSpace(overview) ? Color.FromArgb(100, 106, 115) : Color.FromArgb(74, 81, 88);
        var castText = BuildCastText();
        SetBoxText(_castBox, CompactBlankLines(castText));
        _castBox.ForeColor = castText.StartsWith("暂无") ? Color.FromArgb(100, 106, 115) : Color.FromArgb(74, 81, 88);
        AutoFitBoxes();
        LoadPoster();
        _bPrev.Enabled = hasPrev;
        _bNext.Enabled = hasNext;
        ClosePosterZoom();   // 换片时若海报放大层开着，先关掉
    }

    private void RefreshFields()
    {
        _directorValue.Text = Val("director");
        var actors = _m["actors"] is JsonArray aa
            ? string.Join(" / ", aa.Take(5).Select(x => x is JsonObject o ? ValOf(o, "name") : x?.GetValue<string>() ?? ""))
            : "";
        _actorsValue.Text = actors;
        var overview = Val("overview");
        SetBoxText(_overviewBox, string.IsNullOrWhiteSpace(overview) ? "暂无简介（点上方「搜取影片信息」自动补全），或手工录入豆瓣网址" : CompactBlankLines(overview));
        _overviewBox.ForeColor = string.IsNullOrWhiteSpace(overview)
            ? Color.FromArgb(100, 106, 115) : Color.FromArgb(74, 81, 88);
        var castText = BuildCastText();
        SetBoxText(_castBox, CompactBlankLines(castText));
        _castBox.ForeColor = castText.StartsWith("暂无")
            ? Color.FromArgb(100, 106, 115) : Color.FromArgb(74, 81, 88);
        LoadPoster();
        AutoFitBoxes();
    }

    /// <summary>删除错误信息：清空所有抓取来的信息（海报/主演/导演/简介/演职员表），并刷新主列表筛选。</summary>
    private void ClearOverview()
    {
        string local = Val("poster_local");
        bool hasAny = !string.IsNullOrWhiteSpace(Val("overview"))
            || !string.IsNullOrWhiteSpace(Val("director"))
            || !string.IsNullOrWhiteSpace(Val("poster")) || !string.IsNullOrWhiteSpace(local)
            || (_m["actors"] is JsonArray aa && aa.Count > 0)
            || (_m["cast"] is JsonArray ca0 && ca0.Count > 0)
            || (_m["crew"] is JsonArray cr && cr.Count > 0);
        if (!hasAny) return;

        // 海报：先删本地图片文件，再清空数据字段
        if (!string.IsNullOrWhiteSpace(local)) DeletePosterFile(local);
        _m["poster_local"] = JsonValue.Create("");
        _m["poster"] = JsonValue.Create("");
        // 其余抓取字段全部清空（主演/导演/简介/演职员表）
        _m["overview"] = JsonValue.Create("");
        _m["director"] = JsonValue.Create("");
        _m["actors"] = new JsonArray();
        _m["cast"] = new JsonArray();
        _m["crew"] = new JsonArray();

        // 详情界面立即同步：海报、导演、主演、简介、演职员表
        RefreshFields();
        ClosePosterZoom();   // 若海报放大层正开着，一并关掉

        // 专用回调：写回 movies.json + 按当前分类/搜索条件重建列表，
        // 按演员/导演/简介搜出来的这部影片会立即从结果中消失。
        if (_cleared != null) _cleared();
        else _saved();       // 导入流程没有刷新回调时，退回原地保存
        Text = "影片详情 · 已清空错误信息和海报";
    }

    /// <summary>删除 data\posters 下的本地海报文件（与 LoadPoster 使用相同的向上查找规则）。</summary>
    private static void DeletePosterFile(string local)
    {
        try
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                var p = Path.Combine(dir.FullName, "data", "posters", local);
                if (File.Exists(p)) { File.Delete(p); return; }
                dir = dir.Parent;
            }
        }
        catch { /* 文件被占用或已不存在：不影响数据字段清空 */ }
    }

    /* ---------------- 编辑电影信息 ---------------- */

    private void StartEdit()
    {
        if (_editing) return;
        _editing = true;
        ClearPendingPoster();
        _directorValue.Visible = false; _directorBox.Visible = true; _directorBox.Text = Val("director");
        _actorsValue.Visible = false; _actorsBox.Visible = true; _actorsBox.Text = string.Join(" / ", ActorsFrom(_m));
        _overviewBox.ReadOnly = false; SetBoxText(_overviewBox, CompactBlankLines(Val("overview")));
        _overviewBox.ForeColor = Color.FromArgb(74, 81, 88);
        _overviewBox.BorderStyle = BorderStyle.FixedSingle;   // 编辑态显示边框，明确可编辑
        _overviewBox.BackColor = Color.White;
        // 最下方演员表由上方导演/主演/职员字段派生，只读不可编辑（保持原样，不切换成输入框）
        _btnClearInfo.Visible = false; _btnEdit.Visible = false;
        _btnConfirmEdit.Visible = true; _btnCancelEdit.Visible = true;
        _posterHint.Visible = true;
        AutoFitBoxes();
        _directorBox.Focus();
        Text = "影片详情 · 编辑中";
    }

    private void EndEdit(bool save)
    {
        if (!_editing) return;
        if (save) ApplyEdit(); else ClearPendingPoster();
        _editing = false;
        _directorBox.Visible = false; _directorValue.Visible = true;
        _actorsBox.Visible = false; _actorsValue.Visible = true;
        _overviewBox.ReadOnly = true;
        _overviewBox.BorderStyle = BorderStyle.None; _overviewBox.BackColor = BackColor;
        _btnConfirmEdit.Visible = false; _btnCancelEdit.Visible = false;
        _btnClearInfo.Visible = true; _btnEdit.Visible = true;
        _posterHint.Visible = false;
        RefreshFields();
        Text = save ? "影片详情 · 已保存修改" : "影片详情";
    }

    private void ApplyEdit()
    {
        _m["director"] = JsonValue.Create(_directorBox.Text.Trim());
        var actors = ParseNames(_actorsBox.Text);
        _m["actors"] = actors;
        _m["cast"] = JsonNode.Parse(actors.ToJsonString());
        var ov = _overviewBox.Text;
        _m["overview"] = JsonValue.Create(ov.StartsWith("暂无简介") ? "" : ov);
        // 演员表为只读派生展示，不从它写回 crew（避免丢失与导演同名的职员、或把"主演/职员"标签存进数据）
        if (_pendingPoster != null && _pendingPosterPath != null)
        {
            try
            {
                var id = Val("id");
                var final = Path.Combine(Path.GetDirectoryName(_pendingPosterPath)!, id + ".jpg");
                _pendingPoster.Save(final, ImageFormat.Jpeg);
                _m["poster_local"] = JsonValue.Create(id + ".jpg");
                _m["poster"] = JsonValue.Create("");
            }
            catch { /* 海报保存失败则保留原海报 */ }
        }
        ClearPendingPoster();
        if (_cleared != null) _cleared(); else _saved();   // 导演/演员变化后按当前分类/搜索重建列表
    }

    private void ClearPendingPoster()
    {
        _pendingPoster?.Dispose(); _pendingPoster = null;
        if (_pendingPosterPath != null)
        {
            try { if (File.Exists(_pendingPosterPath)) File.Delete(_pendingPosterPath); } catch { }
            _pendingPosterPath = null;
        }
    }

    /// <summary>点海报弹出二选一：本地图片 / 剪贴板图片（PixPin 等截图工具常直接放内存里）。</summary>
    private void ChoosePoster()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("从本地图片导入...", null, (_, _) => ImportPosterFromFile());
        menu.Items.Add("从剪贴板粘贴图片", null, (_, _) => ImportPosterFromClipboard());
        menu.Show(Cursor.Position);
    }

    private void ImportPosterFromFile()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "选择海报图片", Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.gif|所有文件|*.*"
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            using var fs = new FileStream(ofd.FileName, FileMode.Open, FileAccess.Read);
            using var img = Image.FromStream(fs);
            SetPendingPoster(new Bitmap(img));
        }
        catch (Exception ex) { MessageBox.Show(this, "读取图片失败：" + ex.Message, "导入海报", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void ImportPosterFromClipboard()
    {
        if (!Clipboard.ContainsImage())
        {
            MessageBox.Show(this, "剪贴板中没有图片。请先用 PixPin 等工具截图，再点这里粘贴。", "导入海报",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try { SetPendingPoster(new Bitmap(Clipboard.GetImage())); }
        catch (Exception ex) { MessageBox.Show(this, "读取剪贴板图片失败：" + ex.Message, "导入海报", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void SetPendingPoster(Image img)
    {
        ClosePosterZoom();
        ClearPendingPoster();
        _pendingPoster = img;
        _pendingPosterPath = Path.Combine(GetPosterDir(), Val("id") + "_edit.jpg");
        var old = _posterBox.Image;
        _posterBox.Image = new Bitmap(img);
        old?.Dispose();
    }

    /// <summary>找到程序根目录下的 data\posters（与 LoadPoster / DoubanFetcher 一致）。</summary>
    private static string GetPosterDir()
    {
        var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (dir != null)
        {
            var data = Path.Combine(dir.FullName, "data");
            if (Directory.Exists(data))
            {
                var p = Path.Combine(data, "posters");
                Directory.CreateDirectory(p);
                return p;
            }
            dir = dir.Parent;
        }
        var fallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "posters");
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    private static JsonArray ParseNames(string text)
    {
        var arr = new JsonArray();
        foreach (var s in text.Split(new[] { '/', '，', ',', '、', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var n = s.Trim();
            if (n.Length > 0) arr.Add(JsonValue.Create(n));
        }
        return arr;
    }

    private static JsonArray ParseCrew(string text)
    {
        var arr = new JsonArray();
        foreach (var raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.StartsWith("导演：") || line.StartsWith("主演：")) continue;
            if (line.StartsWith("职员：")) line = line[3..];
            if (line.Length == 0) continue;
            foreach (var tok in line.Split(new[] { '/', '，', ',', '、' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var t = tok.Trim();
                if (t.Length == 0) continue;
                if (t.EndsWith("）") && t.Contains("（"))
                {
                    int i = t.IndexOf('（');
                    var o = new JsonObject
                    {
                        ["name"] = t[..i].Trim(),
                        ["job"] = t[(i + 1)..^1].Trim()
                    };
                    arr.Add(o);
                }
                else arr.Add(JsonValue.Create(t));
            }
        }
        return arr;
    }

    private string CrewTextForEdit()
    {
        if (_m["crew"] is not JsonArray crew || crew.Count == 0) return "";
        // 与 BuildCastText 一致：过滤掉与导演同名的职员，避免编辑时又看到重复的导演
        var dirNames = Val("director").Split(new[] { '/', '、', '，', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim()).Where(s => s.Length > 0).ToHashSet();
        var parts = crew.Select(x =>
                {
                    var name = x is JsonObject o ? ValOf(o, "name") : x?.GetValue<string>() ?? "";
                    var job = x is JsonObject o2 ? ValOf(o2, "job", "department", "role") : "";
                    return (name, job);
                })
            .Where(p => p.name.Length > 0 && !dirNames.Contains(p.name.Trim()))
            .Select(p => p.job.Length > 0 ? p.name + "（" + p.job + "）" : p.name);
        var joined = string.Join(" / ", parts);
        return joined.Length > 0 ? "职员：" + joined : "";
    }

    private long SizeMB() => _m["size"] is JsonValue v && v.TryGetValue<long>(out var l) ? l / 1048576 : 0;
    private string Val(string k) => ValOf(_m, k);

    /// <summary>影片所在文件夹的绝对路径（不含文件名）：优先取 abs_path 的目录，回退用 rel_path 拼 J:\movie\。</summary>
    private string AbsDir()
    {
        var abs = Val("abs_path");
        if (abs.Length > 0)
        {
            try
            {
                var dir = Path.GetDirectoryName(abs);
                if (!string.IsNullOrWhiteSpace(dir)) return dir!;
            }
            catch { }
        }
        var rel = Val("rel_path");
        if (rel.Length == 0) return "";
        try
        {
            var d = Path.GetDirectoryName(rel.Replace('/', '\\'));
            return d?.Length > 0 ? @"J:\movie\" + d : @"J:\movie";
        }
        catch { return @"J:\movie"; }
    }
    private static string ValOf(JsonObject o, params string[] keys)
    {
        foreach (var k in keys)
            if (o.TryGetPropertyValue(k, out var n) && n is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        return "";
    }
    private static bool B(JsonObject o, string k) => o.TryGetPropertyValue(k, out var n) && n is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    /// <summary>分类选择弹窗：所有分类一次显示，自动换行，无横向滚动条。点击只改临时选择，按「完成」才提交。</summary>
    private sealed class CategoryPicker : Form
    {
        private readonly List<string> _selected;              // 弹窗内临时选择，不影响外部数据
        // 地区分类互斥：一本电影只属一个地区
        private static readonly HashSet<string> REGIONS = new(StringComparer.OrdinalIgnoreCase)
            { "印度电影", "国产电影", "欧美电影", "日韩电影" };
        public IReadOnlyCollection<string> Result => _selected;

        public CategoryPicker(IEnumerable<string> cats, IEnumerable<string> current)
        {
            _selected = new List<string>(current);            // 复制一份，取消时原数据毫发无损
            // 兼容旧数据：若已选多个地区，只保留第一个
            bool seenRegion = false;
            _selected.RemoveAll(x =>
            {
                if (!REGIONS.Contains(x)) return false;
                if (seenRegion) return true;
                seenRegion = true;
                return false;
            });
            Text = "选择分类";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(660, 380);
            MinimumSize = new Size(420, 260);
            FormBorderStyle = FormBorderStyle.Sizable;
            Font = F;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(16) };
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoScroll = true, FlowDirection = FlowDirection.LeftToRight };
            root.Controls.Add(flow);
            bool regionStarted = false;
            Control? lastAdded = null;
            foreach (var c in cats.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var b = new Button { Text = c, AutoSize = true, FlatStyle = FlatStyle.Flat, Margin = new Padding(4), Padding = new Padding(8, 4, 8, 4) };
                b.FlatAppearance.BorderColor = Color.FromArgb(227, 230, 234);
                Apply(b, _selected.Contains(c, StringComparer.OrdinalIgnoreCase));

                bool isRegion = REGIONS.Contains(c);
                if (isRegion && !regionStarted && lastAdded != null)
                {
                    // 地区分类另起一行：在前一个按钮（「儿童片」）后断开换行
                    flow.SetFlowBreak(lastAdded, true);
                }

                b.Click += (_, _) =>
                {
                    // 纯内存切换：只改临时集合与按钮配色，不触发任何写盘/重建（这是卡顿的根因）。
                    bool now = !_selected.Contains(c, StringComparer.OrdinalIgnoreCase);
                    if (isRegion)
                    {
                        // 地区 4 选 1：选中任一地区先清掉其它地区，并取消其高亮
                        foreach (var other in REGIONS)
                        {
                            if (string.Equals(other, c, StringComparison.OrdinalIgnoreCase)) continue;
                            _selected.RemoveAll(x => string.Equals(x, other, StringComparison.OrdinalIgnoreCase));
                        }
                        foreach (Control ctl in flow.Controls)
                            if (ctl is Button ob && !string.Equals(ob.Text, c, StringComparison.OrdinalIgnoreCase)
                                && REGIONS.Contains(ob.Text)) Apply(ob, false);
                    }
                    if (now) _selected.Add(c);
                    else _selected.RemoveAll(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase));
                    Apply(b, now);
                };
                flow.Controls.Add(b);
                if (isRegion) regionStarted = true;
                lastAdded = b;
            }

            var done = new Button { Text = "完成", DialogResult = DialogResult.OK, AutoSize = true, Anchor = AnchorStyles.Right };
            root.Controls.Add(done);
            AcceptButton = done;
        }

        private static void Apply(Button b, bool on)
        {
            b.BackColor = on ? Color.FromArgb(51, 112, 255) : Color.White;
            b.ForeColor = on ? Color.White : Color.FromArgb(31, 35, 41);
        }
    }

    /// <summary>网址输入弹窗：粘贴豆瓣影片网址（含 /subject/数字/），确定后返回文本，取消返回 null。</summary>
    private sealed class UrlInputDialog : Form
    {
        private readonly TextBox _box = new();

        private UrlInputDialog(string title)
        {
            Text = "手工录入豆瓣网址";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(560, 150);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            Font = new Font("Microsoft YaHei", 12F);

            Controls.Add(new Label
            {
                Text = "影片：" + title + "\n粘贴豆瓣影片网址，例如 https://movie.douban.com/subject/34780432/",
                AutoSize = true, Location = new Point(16, 14), ForeColor = Color.FromArgb(74, 81, 88)
            });
            _box.Location = new Point(16, 66);
            _box.Size = new Size(528, 30);
            _box.Font = new Font("Microsoft YaHei", 11F);
            Controls.Add(_box);

            var ok = new Button { Text = "抓取", DialogResult = DialogResult.OK, Location = new Point(352, 108), Size = new Size(90, 30) };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Location = new Point(454, 108), Size = new Size(90, 30) };
            Controls.AddRange(new Control[] { ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
        }

        public static string? Ask(Form owner, string title)
        {
            using var dlg = new UrlInputDialog(title);
            return dlg.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg._box.Text)
                ? dlg._box.Text.Trim() : null;
        }
    }
}
