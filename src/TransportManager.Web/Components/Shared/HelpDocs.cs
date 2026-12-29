using System.Text.RegularExpressions;
using Markdig;

namespace TransportManager.Web.Components.Shared;

/// <summary>Bài hướng dẫn sử dụng (Markdown nhúng trong chương trình, thư mục Help). Tên file: số thứ tự-ten-bai.md.</summary>
public static partial class HelpDocs
{
    public sealed record Doc(string Slug, string Title, string Html);

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    [GeneratedRegex(@"^#\s+(.+)$", RegexOptions.Multiline)]
    private static partial Regex H1();

    /// <summary>Nội dung do đội phát triển viết, không phải người dùng nhập: hiển thị HTML trực tiếp.</summary>
    public static readonly IReadOnlyList<Doc> All = Load();

    private static List<Doc> Load()
    {
        var asm = typeof(HelpDocs).Assembly;
        return asm.GetManifestResourceNames().Where(n => n.StartsWith("help/") && n.EndsWith(".md")).Order().Select(n =>
        {
            using var s = asm.GetManifestResourceStream(n)!;
            using var r = new StreamReader(s);
            var md = r.ReadToEnd();
            var slug = Regex.Replace(Path.GetFileNameWithoutExtension(n[5..]), @"^\d+-", "");
            var title = H1().Match(md) is { Success: true } m ? m.Groups[1].Value.Trim() : slug;
            return new Doc(slug, title, Markdown.ToHtml(md, Pipeline));
        }).ToList();
    }

    public static Doc? Find(string? slug) => All.FirstOrDefault(d => d.Slug == slug) ?? All.FirstOrDefault();
}
