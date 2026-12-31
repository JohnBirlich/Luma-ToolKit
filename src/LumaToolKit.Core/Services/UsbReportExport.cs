using System.Net;
using System.Text;
using System.Text.Json;

namespace LumaToolKit.Core.Services;

public sealed record UsbUsage(string Category,string Folder,int Files,long Bytes);
public static class UsbReportExport
{
    public static string Cell(string text)
    {
        var safe = text.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');
        if (safe.TrimStart() is [ '=' or '+' or '-' or '@', .. ]) safe = "'"+safe;
        return "\""+safe.Replace("\"","\"\"")+"\"";
    }

    public static string Render(UsbDiagnosticReport report,string format,bool english)
    {
        string T(string ru,string en) => english ? en : ru;
        var rows = new List<string[]>();
        void Add(string group,string title,object? value,string detail="") =>
            rows.Add([group,title,value?.ToString() ?? "—",detail]);
        Add("Programs",report.ProgramsRoot,report.Bytes,report.Scanned.ToString("O"));
        Add("USB",T("Время, мс","Time, ms"),report.Milliseconds);
        Add("USB",T("Ошибок и пропусков","Warnings and omissions"),report.Warnings.Count);
        Add("USB",T("Всего, байт","Capacity, bytes"),report.Capacity);
        Add("USB",T("Свободно, байт","Free, bytes"),report.Free);
        foreach (var group in report.Usage.GroupBy(u=>u.Category).OrderByDescending(g=>g.Sum(u=>u.Bytes)))
            Add(T("Категория","Category"),group.Key,group.Sum(u=>u.Bytes));
        foreach (var item in report.Usage)
            Add(T("Папка","Folder"),item.Folder,item.Bytes,$"{item.Files} "+T("файлов","files"));
        foreach (var match in report.Matches)
        {
            string label = report.UpdatesOnly.Contains(match.Id) ? T("Только обновление","Update only") :
                english ? match.State.ToString() : match.StateLabel;
            Add(label,match.Name,match.Candidates.Count,match.Resolved == null ? "" : Path.GetRelativePath(report.ProgramsRoot,match.Resolved));
            foreach (var candidate in match.Candidates)
                Add(T("Кандидат","Candidate"),candidate.RelativePath,candidate.Bytes,match.Name);
        }
        foreach (var folder in report.EmptyAppFolders.Concat(report.EmptyVariantFolders))
            Add(T("Пустая папка","Empty folder"),folder,0,T("Только просмотр","Preview only"));
        foreach (var path in report.MissingFolders) Add(T("Отсутствует","Missing"),path,null);
        foreach (var dup in report.DuplicateFiles)
            foreach (var file in dup.Paths) Add("SHA-256",file,dup.Bytes,dup.Sha256);
        string[] fields = [T("Тип","Type"),T("Название","Name"),T("Значение","Value"),T("Сведения","Details")];
        if (format=="json") return JsonSerializer.Serialize(new{fields,rows},new JsonSerializerOptions{WriteIndented=true});
        if (format=="csv") return "\uFEFF"+string.Join("\r\n",rows.Prepend(fields).Select(r=>string.Join(",",r.Select(Cell))));
        if (format!="html") throw new ArgumentException(nameof(format));
        var html = new StringBuilder("<!doctype html><meta charset=utf-8><title>LTK USB</title><style>body{font:15px system-ui;margin:4%}table{border-collapse:collapse;width:100%}td,th{padding:8px;text-align:left;border-bottom:1px solid #ccc;overflow-wrap:anywhere}tr:nth-child(even){background:#f2f5fa}</style><h1>LTK • USB</h1><table>");
        foreach (var row in rows.Prepend(fields))
        {
            html.Append("<tr>");
            foreach (var field in row) html.Append("<td>").Append(WebUtility.HtmlEncode(field)).Append("</td>");
            html.Append("</tr>");
        }
        return html.Append("</table>").ToString();
    }
}
