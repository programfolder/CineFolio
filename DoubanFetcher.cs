using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MovieManager;

/// <summary>
/// 豆瓣元数据抓取（免 API Key）。弹窗「搜取影片信息」按钮用，C# 原生异步实现。
/// 搜索：movie.douban.com/j/subject_suggest?q=片名
/// 详情：m.douban.com/rexxar/api/v2/movie/豆瓣ID
/// </summary>
public static class DoubanFetcher
{
    private static readonly HttpClient Pc = new();
    private static readonly HttpClient Mobile = new();
    private static readonly string PosterDir;

    static DoubanFetcher()
    {
        var bin = AppDomain.CurrentDomain.BaseDirectory;
        // 海报目录：优先 data\posters（卡片墙 media.local 映射到这里），与程序目录一致
        var programDir = FindProgramDir(bin);
        PosterDir = Path.Combine(programDir, "data", "posters");
        Directory.CreateDirectory(PosterDir);

        Pc.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36");
        Mobile.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (iPhone; CPU iPhone OS 15_0 like Mac OS X) AppleWebKit/605.1.15 Mobile/15E148");
        Mobile.DefaultRequestHeaders.Referrer = new Uri("https://m.douban.com/");
        Pc.Timeout = TimeSpan.FromSeconds(15);
        Mobile.Timeout = TimeSpan.FromSeconds(15);
    }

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

    public sealed class Result
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = "";
        public string MatchedTitle { get; set; } = "";
        public string MatchedYear { get; set; } = "";
        public int Score { get; set; }
        public Dictionary<string, object?> Fields { get; set; } = new();
    }

    /// <summary>抓取入口：返回要写入影片 JsonObject 的字段字典。不直接改对象，由调用方决定写回。</summary>
    public static async Task<Result> FetchAsync(string title, string titleEn, string year, string movieId,
        Dictionary<string, string>? queryFix = null)
    {
        var r = new Result();
        try
        {
            string query = queryFix != null && queryFix.TryGetValue(title, out var fixedQ) ? fixedQ : title;
            bool chineseQuery = HasChinese(query);
            if (!chineseQuery && !string.IsNullOrWhiteSpace(titleEn) &&
                !Regex.IsMatch(titleEn, @"S\d+E\d+", RegexOptions.IgnoreCase))
            {
                query = Regex.Split(titleEn, @"\s+(?:HD|BD|1080|720|WEB|x264)", RegexOptions.IgnoreCase)[0].Trim();
            }
            if (string.IsNullOrWhiteSpace(query)) { r.Message = "无有效片名"; return r; }

            var cands = await SearchAsync(query);
            // 中文片名在豆瓣 suggest 里常常搜不到（如「奥黛丽」中文查返回空、英文名 Audrey 才能命中），
            // 中文无结果时回退用英文名再搜一次，避免整部片匹配失败。
            if (cands.Count == 0 && chineseQuery && !string.IsNullOrWhiteSpace(titleEn) &&
                !Regex.IsMatch(titleEn, @"S\d+E\d+", RegexOptions.IgnoreCase))
            {
                var enQuery = Regex.Split(titleEn, @"\s+(?:HD|BD|1080|720|WEB|x264)", RegexOptions.IgnoreCase)[0].Trim();
                if (enQuery.Length > 0 && enQuery != query)
                {
                    query = enQuery;
                    cands = await SearchAsync(enQuery);
                }
            }
            if (cands.Count == 0) { r.Message = "豆瓣无搜索结果（可能被限流或该片无收录）"; return r; }

            (int score, Cand best)? top = null;
            foreach (var c in cands)
            {
                if (!string.IsNullOrEmpty(c.Type) && c.Type != "movie" && c.Type != "tv") continue;
                // 中文名查英文片名、或英文名查中文片名时，用 sub_title（原名）一起匹配，取最高分
                int sc = MatchScore(query, c.Title, c.Year, year);
                if (!string.IsNullOrEmpty(c.SubTitle))
                {
                    int sc2 = MatchScore(query, c.SubTitle, c.Year, year);
                    if (sc2 > sc) sc = sc2;
                }
                if (top == null || sc > top.Value.score) top = (sc, c);
            }
            if (top == null || top.Value.score < 55)
            {
                r.Message = "匹配度不足，为避免抓错已跳过" + (top != null ? $"（最高匹配 {top.Value.score}：{top.Value.best.Title}）" : "");
                if (top != null) { r.Score = top.Value.score; r.MatchedTitle = top.Value.best.Title; }
                return r;
            }

            var cand = top.Value.best;
            r.Score = top.Value.score;
            r.MatchedTitle = cand.Title;
            r.MatchedYear = cand.Year;
            await Task.Delay(800);   // 详情接口稍微放慢，降低限流风险
            var d = await GetJsonAsync(Mobile, "https://m.douban.com/rexxar/api/v2/movie/" + cand.Id);
            if (d == null) { r.Message = "详情接口无响应"; return r; }

            return await FetchDetailAsync(d, cand.Id, movieId, r,
                $"已抓取：{cand.Title}（{cand.Year}），匹配 {top.Value.score}");
        }
        catch (Exception ex)
        {
            r.Message = "抓取失败：" + ex.Message;
        }
        return r;
    }

    /// <summary>手工录入网址入口：从用户粘贴的豆瓣网址解析 subject id，跳过搜索/匹配直接按 id 抓详情。</summary>
    public static async Task<Result> FetchByUrlAsync(string url, string movieId)
    {
        var r = new Result();
        var m = Regex.Match(url ?? "", @"/subject/(\d+)");
        if (!m.Success) { r.Message = "网址无效：未找到 /subject/数字 形式的影片 id"; return r; }
        var id = m.Groups[1].Value;
        try
        {
            var d = await GetJsonAsync(Mobile, "https://m.douban.com/rexxar/api/v2/movie/" + id);
            if (d == null) { r.Message = "详情接口无响应（可能限流，请稍后重试）"; return r; }
            return await FetchDetailAsync(d, id, movieId, r, "已按网址抓取：" + NodeStr(d["title"]));
        }
        catch (Exception ex) { r.Message = "抓取失败：" + ex.Message; }
        return r;
    }

    /// <summary>详情 JSON → 字段字典 + 海报下载（自动匹配与手工网址共用）。</summary>
    private static async Task<Result> FetchDetailAsync(JsonNode d, string id, string movieId, Result r, string doneMessage)
    {
            var actors = new JsonArray();
            var actorNames = new List<string>();
            if (d["actors"] is JsonArray aa)
                foreach (var a in aa)
                {
                    var name = NodeStr(a is JsonObject o ? o["name"] : null);
                    if (name.Length == 0) continue;
                    actorNames.Add(name);
                    if (actors.Count < 12) actors.Add(new JsonObject { ["name"] = name });
                }
            var directors = new JsonArray();
            var directorNames = new List<string>();
            if (d["directors"] is JsonArray da)
                foreach (var x in da)
                {
                    var name = NodeStr(x is JsonObject o ? o["name"] : null);
                    if (name.Length == 0) continue;
                    directorNames.Add(name);
                    directors.Add(new JsonObject { ["name"] = name });
                }

            var intro = NodeStr(d["intro"]);
            var yearV = NodeStr(d["year"]);
            string posterUrl = NodeStr(d["cover_url"]);
            if (posterUrl.Length == 0 && d["pic"] is JsonObject pic)
                posterUrl = NodeStr(pic["large"]);
            string pub = "";
            if (d["pubdate"] is JsonArray pd && pd.Count > 0) pub = NodeStr(pd[0]);

            var fields = new Dictionary<string, object?>
            {
                ["overview"] = intro,
                ["director"] = string.Join(" / ", directorNames),
                ["actors"] = actors,
                ["cast"] = BuildArray(actorNames, 20),
                ["crew"] = directors,
                ["poster"] = posterUrl,
                ["release_date"] = pub,
                ["year"] = yearV,
                ["tmdb_id"] = "douban:" + id,
            };

            if (posterUrl.Length > 0)
            {
                var local = await DownloadPosterAsync(posterUrl, movieId);
                if (local.Length > 0) fields["poster_local"] = local;
            }

            r.Fields = fields;
            r.Ok = true;
            r.Message = doneMessage;
            return r;
    }

    private static JsonArray BuildArray(IEnumerable<string> names, int max)
    {
        var arr = new JsonArray();
        foreach (var n in names.Take(max)) arr.Add(new JsonObject { ["name"] = n });
        return arr;
    }

    private static async Task<string> DownloadPosterAsync(string url, string movieId)
    {
        try
        {
            var path = Path.Combine(PosterDir, movieId + ".jpg");
            if (File.Exists(path) && new FileInfo(path).Length > 2000) return movieId + ".jpg";
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Referrer = new Uri("https://movie.douban.com/");
            var bytes = await Mobile.GetByteArrayAsync(url);
            if (bytes.Length < 2000) return "";
            await File.WriteAllBytesAsync(path, bytes);
            return movieId + ".jpg";
        }
        catch { return ""; }
    }

    private sealed record Cand(string Id, string Title, string Year, string Type, string SubTitle);

    private static async Task<List<Cand>> SearchAsync(string query)
    {
        var url = "https://movie.douban.com/j/subject_suggest?q=" + Uri.EscapeDataString(query);
        for (int k = 0; k < 3; k++)
        {
            var node = await GetJsonAsync(Pc, url);
            var list = new List<Cand>();
            if (node is JsonArray arr)
            {
                foreach (var it in arr)
                {
                    if (it is not JsonObject o) continue;
                    var surl = NodeStr(o["url"]);
                    var m = Regex.Match(surl, @"/subject/(\d+)");
                    if (!m.Success) continue;
                    list.Add(new Cand(m.Groups[1].Value, NodeStr(o["title"]), NodeStr(o["year"]),
                        NodeStr(o["type"]), NodeStr(o["sub_title"])));
                }
            }
            if (list.Count > 0) return list;
            await Task.Delay(2500);   // 空结果多半是限流，等一下重试
        }
        return new List<Cand>();
    }

    private static async Task<JsonNode?> GetJsonAsync(HttpClient client, string url)
    {
        try
        {
            var text = await client.GetStringAsync(url);
            return JsonNode.Parse(text);
        }
        catch { return null; }
    }

    private static bool HasChinese(string s) => s.Any(c => c >= '\u4e00' && c <= '\u9fff');

    private static string NodeStr(JsonNode? n)
    {
        if (n == null) return "";
        try { return n.GetValue<string>() ?? ""; } catch { return ""; }
    }

    // 繁体→简体常用字表：豆瓣候选标题常用繁体（如「情書」），本地多为简体，
    // 不转换会因一个繁简字让 LCS 从 100 掉到 58，低于 60 阈值被误判为“匹配度不足”。
    // 系统无 StrConv 的简体区域支持，故用内置映射表（覆盖片名高频繁体字）。
    private static readonly Dictionary<char, char> T2S = BuildT2S();
    private static Dictionary<char, char> BuildT2S()
    {
        // 每对为「繁,简」，显式列出避免对齐字符串错位。覆盖电影片名高频繁体字。
        var pairs = new (char t, char s)[]
        {
            ('書','书'),('給','给'),('國','国'),('學','学'),('運','运'),('動','动'),('畫','画'),('物','物'),
            ('語','语'),('氣','气'),('萬','万'),('與','与'),('從','从'),('眾','众'),('傳','传'),
            ('說','说'),('對','对'),('的','的'),('話','话'),('時','时'),('後','后'),('裡','里'),
            ('為','为'),('這','这'),('個','个'),('來','来'),('還','还'),('會','会'),('員','员'),
            ('體','体'),('演','演'),('藝','艺'),('聲','声'),('音','音'),('風','风'),('雲','云'),
            ('雷','雷'),('電','电'),('單','单'),('車','车'),('輪','轮'),('馬','马'),('鳥','鸟'),
            ('魚','鱼'),('龍','龙'),('鳳','凤'),('龜','龟'),('獅','狮'),('虎','虎'),('貓','猫'),
            ('狗','狗'),('兒','儿'),('女','女'),('們','们'),('爺','爷'),('媽','妈'),('爸','爸'),
            ('姐','姐'),('弟','弟'),('哥','哥'),('嫂','嫂'),('婆','婆'),('孫','孙'),('劉','刘'),
            ('楊','杨'),('趙','赵'),('黃','黄'),('周','周'),('吳','吴'),('鄭','郑'),('王','王'),
            ('馮','冯'),('陳','陈'),('褚','褚'),('衛','卫'),('蔣','蒋'),('沈','沈'),('韓','韩'),
            ('唐','唐'),('曹','曹'),('許','许'),('鄧','邓'),('蕭','萧'),('謝','谢'),('羅','罗'),
            ('程','程'),('袁','袁'),('彭','彭'),('蘇','苏'),('盧','卢'),('蔡','蔡'),('賈','贾'),
            ('丁','丁'),('魏','魏'),('薛','薛'),('葉','叶'),('閻','阎'),('餘','余'),('潘','潘'),
            ('杜','杜'),('戴','戴'),('夏','夏'),('鍾','钟'),('汪','汪'),('田','田'),('任','任'),
            ('姜','姜'),('範','范'),('方','方'),('石','石'),('姚','姚'),('譚','谭'),('廖','廖'),
            ('鄒','邹'),('熊','熊'),('金','金'),('陸','陆'),('郝','郝'),('孔','孔'),('白','白'),
            ('崔','崔'),('康','康'),('毛','毛'),('邱','邱'),('秦','秦'),('江','江'),('史','史'),
            ('顧','顾'),('侯','侯'),('邵','邵'),('孟','孟'),('段','段'),('錢','钱'),('湯','汤'),
            ('尹','尹'),('黎','黎'),('易','易'),('常','常'),('武','武'),('喬','乔'),('賀','贺'),
            ('賴','赖'),('龔','龚'),('文','文'),('優','优'),('靈','灵'),('異','异'),('夢','梦'),
            ('愛','爱'),('戰','战'),('爭','争'),('無','无'),('歲','岁'),('親','亲'),('覺','觉'),
            ('應','应'),('實','实'),('陰','阴'),('陽','阳'),('開','开'),('關','关'),('難','难'),
            ('過','过'),('進','进'),('樂','乐'),('殺','杀'),('賊','贼'),('亞','亚'),
            ('西','西'),('麗','丽'),('貝','贝'),('見','见'),('覺','觉'),('觀','观'),('視','视'),
            ('尋','寻'),('憶','忆'),('淚','泪'),('誤','误'),('錯','错'),('準','准'),('級','级'),
            ('漿','浆'),('劇','剧'),('場','场'),('導','导'),('製','制'),('衝','冲'),('縫','缝'),
            ('線','线'),('紅','红'),('綠','绿'),('藍','蓝'),('黑','黑'),('獵','猎'),('艷','艳'),
        };
        var d = new Dictionary<char, char>();
        foreach (var (t, s) in pairs) if (t != s) d[t] = s;
        return d;
    }

    private static string Norm(string s)
    {
        s = (s ?? "").ToLowerInvariant();
        // 繁体统一转简体：豆瓣候选标题常用繁体（如「情書」），本地为简体（「情书」），
        // 不转换会因一个繁简字让 LCS 从 100 掉到 58，低于 60 阈值被误判为“匹配度不足”。
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (var ch in s) sb.Append(T2S.TryGetValue(ch, out var t) ? t : ch);
            s = sb.ToString();
        }
        s = Regex.Replace(s, @"[（(].*?[)）]", " ");
        s = Regex.Replace(s, @"\bs\d{1,2}e\d{1,2}\b.*$", " ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\b(1080p|720p|2160p|4k|hdr|bluray|bdrip|web-dl|hd|bd|x264|aac|dd5\.1)\b", " ");
        s = Regex.Replace(s, @"[\[【].*?[\]】]", " ");
        s = Regex.Replace(s, @"[^0-9a-z\u4e00-\u9fff]+", " ");
        return string.Join("", s.Split());
    }

    private static int MatchScore(string query, string candTitle, string candYear, string wantYear)
    {
        var q = Norm(query);
        var c = Norm(candTitle);
        if (q.Length == 0 || c.Length == 0) return 0;
        int score;
        if (q == c) score = 100;
        else if (q.Contains(c) || c.Contains(q)) score = 80;
        else
        {
            // 最长公共子序列比例
            int[,] dp = new int[q.Length + 1, c.Length + 1];
            for (int i = 1; i <= q.Length; i++)
                for (int j = 1; j <= c.Length; j++)
                    dp[i, j] = q[i - 1] == c[j - 1] ? dp[i - 1, j - 1] + 1 : Math.Max(dp[i - 1, j], dp[i, j - 1]);
            score = (int)(70.0 * dp[q.Length, c.Length] / Math.Max(q.Length, c.Length));
        }
        if (!string.IsNullOrEmpty(wantYear) && !string.IsNullOrEmpty(candYear) && wantYear.Trim() == candYear.Trim())
            score += 15;
        return score;
    }
}
