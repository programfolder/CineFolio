using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.VisualBasic.FileIO;

namespace MovieManager;

public partial class Form1 : Form
{
    // 运行目录 bin\Release\net6.0-windows\ -> 向上两级到 program\（含 data\）
    private static readonly string BinDir = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly string ProgramDir = FindProgramDir(BinDir);
    private static readonly string DataDir = Path.Combine(ProgramDir, "data");
    private static readonly string MoviesFile = Path.Combine(BinDir, "movies.json");   // 运行时数据：与 exe 同目录（data\ 那份仅用于梳理基础数据）
    private static readonly string WebRoot = Path.Combine(ProgramDir, "MovieManager", "wwwroot");
    private static readonly string DataJsFile = Path.Combine(WebRoot, "data.js");
    private static readonly string ConfigFile = Path.Combine(ProgramDir, "config.json");

    private JsonArray _movies = new();
    private readonly Dictionary<string, JsonObject> _byId = new(StringComparer.OrdinalIgnoreCase);
    private string _potPlayer = "";
    private bool _moviesLoaded = false; // 首次收到前端消息时才解析 JSON，加快冷启动

    public Form1()
    {
        InitializeComponent();
        // 窗口标题栏/任务栏图标：优先从 exe 自身提取（图标已嵌入为 ApplicationIcon）
        try
        {
            var ico = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (ico != null)
                this.Icon = ico;
        }
        catch { /* 图标加载失败不影响程序 */ }
    }

    /// <summary>从输出目录向上找含 data\ 与 MovieManager\wwwroot\ 的 program 目录（不依赖 movies.json）</summary>
    private static string FindProgramDir(string start)
    {
        var dir = new DirectoryInfo(start);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "data")) &&
                Directory.Exists(Path.Combine(dir.FullName, "MovieManager", "wwwroot")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return start;
    }

    private async void Form1_Load(object? sender, EventArgs e)
    {
        LoadConfig();
        EnsureDataJs();   // 仅当 movies.json 更新时才重建 data.js，避免每次启动做全量序列化

        webView.WebMessageReceived += WebView_WebMessageReceived;
        webView.NavigationCompleted += (_, e2) => { if (e2.IsSuccess) loading.Visible = false; };
        webView.CoreWebView2InitializationCompleted += (_, __) =>
        {
            var core = webView.CoreWebView2;
            core.SetVirtualHostNameToFolderMapping("app.local", WebRoot, CoreWebView2HostResourceAccessKind.Allow);
            core.SetVirtualHostNameToFolderMapping("media.local", DataDir, CoreWebView2HostResourceAccessKind.Allow);
            // 演职员等外部链接交给系统浏览器，不在程序内打开
            core.NewWindowRequested += (s2, e2) =>
            {
                e2.Handled = true;
                if (!string.IsNullOrWhiteSpace(e2.Uri)) OpenUrl(e2.Uri);
            };
        };

        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(DataDir, "webview2"));
        await webView.EnsureCoreWebView2Async(env);
        webView.Source = new Uri("http://app.local/index.html");
    }

    /// <summary>只在数据文件比 data.js 新时才重建，省去启动时的全量解析/序列化。</summary>
    private void EnsureDataJs()
    {
        try
        {
            if (File.Exists(DataJsFile) && File.Exists(MoviesFile)
                && File.GetLastWriteTimeUtc(MoviesFile) <= File.GetLastWriteTimeUtc(DataJsFile))
                return;
        }
        catch { /* 时间戳读取失败则保守重建 */ }
        WriteDataJs();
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
        catch { /* 配置损坏则自动探测 */ }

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
        if (!File.Exists(MoviesFile))
        {
            _movies = new JsonArray();
            return;
        }
        var node = JsonNode.Parse(File.ReadAllText(MoviesFile));
        if (node is not JsonArray arr)
        {
            _movies = new JsonArray();
            return;
        }
        // 直接用解析出的数组作为内存数据源。
        // 不能 new JsonArray() 再 Add(o)：o 已有父节点 arr，net6 的 JsonNode 会抛
        // "The node already has a parent"（net8 才有 DeepClone）。
        _movies = arr;
        foreach (var n in arr)
        {
            if (n is not JsonObject o) continue;
            var id = o["id"]?.GetValue<string>() ?? "";
            if (string.IsNullOrEmpty(id)) continue;
            _byId[id] = o;
        }
    }

    /// <summary>把数据写成 JS 变量文件供前端加载（含 PotPlayer 配置）。
    /// 直接引用 movies.json 原文，避免启动时再做一次全量 JsonNode 解析+序列化。</summary>
    private void WriteDataJs()
    {
        var json = File.Exists(MoviesFile) ? File.ReadAllText(MoviesFile) : "[]";
        var cfg = JsonSerializer.Serialize(new
        {
            potplayerFound = !string.IsNullOrWhiteSpace(_potPlayer),
            potplayer = _potPlayer.Replace("\\", "/"),
            programDir = ProgramDir.Replace("\\", "/")
        });
        File.WriteAllText(DataJsFile, "window.MOVIES=" + json + ";\nwindow.CFG=" + cfg + ";\n");
    }

    /// <summary>首次收到前端消息时才真正解析 JSON 到内存，加快冷启动。</summary>
    private void EnsureMoviesLoaded()
    {
        if (_moviesLoaded) return;
        LoadMovies();
        _moviesLoaded = true;
    }

    private void SaveMovies()
    {
        File.WriteAllText(MoviesFile,
            _movies.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        WriteDataJs();
    }

    private async void WebView_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        EnsureMoviesLoaded(); // 首次操作时才解析数据，冷启动更快
        JsonObject? msg;
        try { msg = JsonNode.Parse(e.WebMessageAsJson)?.AsObject(); }
        catch { return; }
        if (msg == null) return;

        var action = msg["action"]?.GetValue<string>() ?? "";
        var id = msg["id"]?.GetValue<string>() ?? "";

        switch (action)
        {
            case "play": PlayMovie(id); break;
            case "openFolder": OpenFolder(id); break;
            case "openLink":
                var url = msg["url"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrWhiteSpace(url)) OpenUrl(url);
                break;
            case "delete": DeleteMovie(id); break;
            case "setField": SetField(id, msg["field"]?.GetValue<string>() ?? "", msg["value"]); break;
            case "setPotPlayer": SetPotPlayer(msg["path"]?.GetValue<string>() ?? ""); break;
        }
        await Task.CompletedTask;
    }

    private void SetPotPlayer(string path)
    {
        if (!File.Exists(path))
        {
            MessageBox.Show($"PotPlayer 路径不存在：\n{path}", "设置失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _potPlayer = path;
        try
        {
            var cfg = JsonNode.Parse(File.Exists(ConfigFile) ? File.ReadAllText(ConfigFile) : "{}")?.AsObject() ?? new JsonObject();
            cfg["potplayer"] = path;
            File.WriteAllText(ConfigFile, cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            WriteDataJs();
        }
        catch { }
        MessageBox.Show("PotPlayer 路径已保存", "设置成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void PlayMovie(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        var path = m["abs_path"]?.GetValue<string>() ?? "";
        if (!File.Exists(path))
        {
            MessageBox.Show($"文件不存在：\n{path}", "无法播放", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(_potPlayer) || !File.Exists(_potPlayer))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return;
        }
        Process.Start(new ProcessStartInfo(_potPlayer)
        {
            Arguments = "\"" + path + "\"",
            UseShellExecute = true
        });
    }

    private void OpenFolder(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        var path = m["abs_path"]?.GetValue<string>() ?? "";
        if (!File.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe")
        {
            Arguments = "/select,\"" + path + "\"",
            UseShellExecute = true
        });
    }

    private void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    private void DeleteMovie(string id)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        var path = m["abs_path"]?.GetValue<string>() ?? "";
        var title = m["title"]?.GetValue<string>() ?? "";
        if (!File.Exists(path))
        {
            MessageBox.Show($"文件不存在：\n{path}", "无法删除", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var result = MessageBox.Show(
            $"确定把这部影片移到回收站吗？（可恢复）\n\n《{title}》\n{path}",
            "删除到回收站", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (result != DialogResult.Yes) return;

        try
        {
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            _movies.Remove(m);
            _byId.Remove(id);
            SaveMovies();
            _ = EvalAsync("window.onDeleted(" + JsonSerializer.Serialize(id) + ");");
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SetField(string id, string field, JsonNode? value)
    {
        if (!_byId.TryGetValue(id, out var m)) return;
        if (field is "favorite")
        {
            var v = value?.GetValue<bool>() ?? false;
            m["favorite"] = JsonValue.Create(v);
            m["fav_manual"] = JsonValue.Create(v); // 记录手动意图，重新扫描时不再按目录覆盖
        }
        else if (field is "manual_title")
        {
            var v = value?.GetValue<string>() ?? "";
            m["manual_title"] = JsonValue.Create(v);
            // 同步更新 title：前端展示读 title，且重新扫描时 manual_title 优先恢复
            if (!string.IsNullOrWhiteSpace(v)) m["title"] = JsonValue.Create(v);
        }
        else if (field is "category" or "director" or "release_date")
        {
            m[field] = JsonValue.Create(value?.GetValue<string>() ?? "");
        }
        else if (field is "actors")
        {
            // net6 无 DeepClone，用序列化往返复制
            var arr = value != null ? JsonNode.Parse(value.ToJsonString()) : new JsonArray();
            m[field] = arr ?? new JsonArray();
        }
        else return;
        SaveMovies();
    }

    private async Task EvalAsync(string script)
    {
        try { await webView.ExecuteScriptAsync(script); }
        catch { }
    }
}
