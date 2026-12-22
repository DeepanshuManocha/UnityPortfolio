using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>Turn the room's public data into static HTML. Nothing is loaded by the WebGL player.</summary>
public sealed class PortfolioSeoBuild : IPostprocessBuildWithReport
{
    const string TemplateName = "Fixed Webgl Template";
    const string Template = "Assets/WebGLTemplates/" + TemplateName;
    const string AboutPath = "Assets/Data/AboutSection.asset";
    const string ProjectsPath = "Assets/Data/Projects/ProjectsSection.asset";
    const string TextPage = "portfolio/index.html";

    public int callbackOrder => 100;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.WebGL ||
            PlayerSettings.WebGL.template != "PROJECT:" + TemplateName) return;

        Export(report.summary.outputPath);
    }

    [MenuItem("Tools/Portfolio/Refresh SEO in Build")]
    public static void RefreshBuild()
    {
        Export("Build");
    }

    // Run this after Unity has resolved the loader filename. A refresh of a previous build
    // reuses that filename, including any hash, and leaves the player and its settings alone.
    public static void Export(string folder)
    {
        var about = AssetDatabase.LoadAssetAtPath<AboutSectionData>(AboutPath);
        var section = AssetDatabase.LoadAssetAtPath<ProjectsSectionData>(ProjectsPath);
        if (!about || !section)
            throw new BuildFailedException($"Portfolio SEO requires {AboutPath} and {ProjectsPath}.");

        string homePath = Path.Combine(folder, "index.html");
        string pagePath = Path.Combine(folder, TextPage);
        if (!File.Exists(homePath) || !File.Exists(pagePath))
            throw new BuildFailedException("Expected an existing portfolio WebGL build in " + folder);

        string current = File.ReadAllText(homePath);
        var loader = Regex.Match(current, @"<script src=""Build/([^""/\\]+\.loader\.js)"">");
        if (!current.Contains("id=\"unity-canvas\"") || !loader.Success ||
            !File.Exists(Path.Combine(folder, "Build", loader.Groups[1].Value)))
            throw new BuildFailedException("Missing the portfolio WebGL loader in " + homePath);

        var values = PageValues(about, section);
        string home = File.ReadAllText(Template + "/index.html")
            .Replace("{{{ LOADER_FILENAME }}}", loader.Groups[1].Value);
        string page = File.ReadAllText(Template + "/" + TextPage);
        // A single pass prevents user content containing a placeholder from becoming a template.
        string Fill(string source) => Regex.Replace(source, @"@@([A-Z_]+)@@", m => values[m.Groups[1].Value]);
        home = Fill(home);
        page = Fill(page);

        // Refreshing an existing deployment must also add the icon supplied by the template.
        string favicon = Path.Combine(folder, "favicon.ico");
        byte[] icon = File.ReadAllBytes(Template + "/favicon.ico");
        if (!File.Exists(favicon) || !File.ReadAllBytes(favicon).SequenceEqual(icon))
            File.WriteAllBytes(favicon, icon);

        WriteChanged(homePath, home);
        WriteChanged(pagePath, page);
        WriteChanged(Path.Combine(folder, "TemplateData/portfolio.css"),
            File.ReadAllText(Template + "/TemplateData/portfolio.css"));
    }

    static void WriteChanged(string path, string content)
    {
        if (File.Exists(path) && File.ReadAllText(path) == content) return;
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }

    static string Html(string value) => WebUtility.HtmlEncode(value ?? "");

    // HTML encoding is not valid inside a JSON string. Escape '<' to prevent </script>.
    static string Json(object value) => JsonConvert.SerializeObject(value).Replace("<", @"\u003c");

    internal static Dictionary<string, string> PageValues(AboutSectionData about, ProjectsSectionData section)
    {
        var projects = section.Projects.Where(p => p && !p.IsHidden).ToList();
        string name = about.DisplayName?.Trim() ?? "";
        string role = about.Role?.Trim() ?? "";
        if (name.Length == 0 || role.Length == 0 || projects.Any(p => string.IsNullOrWhiteSpace(p.Title)))
            throw new BuildFailedException("Set your display name, role and every visible project's title before export.");

        string count = projects.Count == 1 ? "1 project" : projects.Count + " projects";
        int split = name.LastIndexOf(' ');
        string heading = split < 0 ? Html(name) : Html(name.Substring(0, split)) +
            " <span>" + Html(name.Substring(split + 1)) + "</span>";
        int suffix = role.IndexOf('&');
        string loadingRole = suffix < 0 ? Html(role) : Html(role.Substring(0, suffix)) +
            Html(role.Substring(suffix)).Replace(" ", "&nbsp;");
        // The About panel already shows a rich-text heading such as "5+ Years of Experience".
        // Omit the experience claim if the heading no longer specifies a number of years.
        string industries = Regex.Replace(about.IndustriesTitle ?? "", "<[^>]*>", "");
        string years = Regex.Match(industries, @"\b[0-9]{1,2}\+?(?=\s+years\b)", RegexOptions.IgnoreCase).Value;
        var skills = Labels(projects.SelectMany(p => p.TechStack).Where(t => t).Select(t => t.DisplayName));
        string description = $"Explore {count} by {name}, {role}";
        if (projects.Count > 1)
            description += $", including {projects[0].Title.Trim()} and {projects[1].Title.Trim()}";
        description += ".";

        return new Dictionary<string, string>
        {
            ["NAME"] = Html(name),
            ["HEADING"] = heading,
            ["ROLE"] = Html(role),
            ["ROLE_ALT"] = Html(role.Replace("&", "and")),
            ["LOADING_ROLE"] = loadingRole,
            ["EXPERIENCE"] = years == "" ? "" : $", built over {years} years as a developer and team lead",
            ["LOADING_EXPERIENCE"] = years == "" ? "" : $"<strong>{years}</strong> years in game development",
            ["BIO"] = RichText(about.Bio),
            ["JSON_NAME"] = Json(name),
            ["JSON_ROLE"] = Json(role),
            ["JSON_SKILLS"] = Json(skills),
            ["DESCRIPTION"] = Html(description),
            ["COUNT"] = count,
            ["ARTICLES"] = Articles(projects)
        };
    }

    static string[] Labels(IEnumerable<string> items) => items
        .Where(item => !string.IsNullOrWhiteSpace(item)).Select(item => item.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    // Preserve existing inbound links to titles that used a shorter anchor on the original site.
    static string Anchor(string title)
    {
        string id = Regex.Replace(title.ToLowerInvariant().Replace("&", " and "), @"[^\p{L}\p{Nd}]+", "-").Trim('-');
        return id switch
        {
            "micromentor-icsi-2-0" => "micromentor",
            "reborn-care" => "reborn",
            "dbs-promi" => "promi",
            "" => "project",
            _ => id
        };
    }

    static string Articles(IEnumerable<ProjectData> projects)
    {
        var html = new StringBuilder();
        var ids = new HashSet<string> { "projects", "top", "empty", "count", "search" };
        foreach (var p in projects)
        {
            string slug = Anchor(p.Title);
            string id = slug;
            for (int n = 2; !ids.Add(id); n++) id = slug + "-" + n;

            var stack = Labels(p.TechStack.Where(t => t).Select(t => t.DisplayName));
            var tags = Labels(p.Tags.Where(t => t != null).Select(t => t.Label))
                .Except(stack, StringComparer.OrdinalIgnoreCase).ToArray();
            var filters = Labels(p.Categories.Where(c => c).Select(c => c.DisplayName));
            string search = string.Join(" ", filters);
            if (search.Contains("VR")) search += " virtual reality";
            if (stack.Concat(tags).Contains("Mixed Reality", StringComparer.OrdinalIgnoreCase)) search += " MR";
            if (!string.IsNullOrWhiteSpace(p.ShortDescription)) search += " " + p.ShortDescription.Trim();

            html.Append("      <article id=\"").Append(id).Append("\" data-search=\"").Append(Html(search)).Append("\">\n")
                .Append("        <div><h3>").Append(Html(p.Title.Trim())).Append("</h3>");
            if (!string.IsNullOrWhiteSpace(p.RoleTitle))
                html.Append("<p>").Append(Html(p.RoleTitle)).Append("</p>");
            if (!string.IsNullOrWhiteSpace(p.Organization))
                html.Append("<small>").Append(Html(p.Organization)).Append("</small>");
            if (stack.Length > 0)
                html.Append("<small class=\"tech\">").Append(Html(string.Join(" · ", stack))).Append("</small>");
            if (tags.Length > 0)
                html.Append("<small class=\"topics\">").Append(Html(string.Join(" · ", tags))).Append("</small>");
            html.Append("</div>\n        <div>\n");

            Paragraphs(html, string.IsNullOrWhiteSpace(p.About) ? p.ShortDescription : p.About);
            Paragraphs(html, p.Role);
            foreach (var link in p.ExternalLinks)
                if (link != null && link.TryGetUrl(out string url))
                    html.Append("          <a href=\"").Append(Html(PublicLink(url))).Append("\">")
                        .Append(Html(link.Label)).Append("</a>\n");
            html.Append("        </div>\n      </article>\n");
        }
        return html.ToString().TrimEnd('\n');
    }

    // Google share URLs sometimes include the account ID of the person who copied the link.
    static string PublicLink(string url)
    {
        var uri = new Uri(url);
        if (uri.Host != "docs.google.com" && uri.Host != "drive.google.com") return url;
        var parts = uri.Query.TrimStart('?').Split('&').Where(q => !q.StartsWith("ouid=", StringComparison.OrdinalIgnoreCase));
        return new UriBuilder(uri) { Query = string.Join("&", parts) }.Uri.AbsoluteUri;
    }

    static void Paragraphs(StringBuilder html, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (string part in Regex.Split(text.Trim(), @"\r?\n\s*\r?\n"))
            html.Append("          <p>").Append(RichText(part)).Append("</p>\n");
    }

    // Keep TMP emphasis, never interpret arbitrary asset text as HTML.
    static string RichText(string text)
    {
        string plain = Regex.Replace(text ?? "", @"</?(?:color|size|font|i|u|align|style|smallcaps|nobr)(?:=[^>]*)?>", "");
        return Regex.Replace(Html(plain), @"&lt;b&gt;(.+?)&lt;/b&gt;", "<strong>$1</strong>", RegexOptions.Singleline);
    }
}
