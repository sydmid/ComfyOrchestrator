using System.Text;

namespace ComfyOrchestrator.Application.Features.MaterialKits;

public static class MaterialKitCsvHelper
{
    public static readonly string[] ExpectedHeaders =
    [
        "NameEn",
        "NameFa",
        "Category",
        "PreferredRecipeId",
        "HookClaimFa",
        "DurabilityClaimFa",
        "UseCaseClaimFa",
        "LuxuryClaimFa",
        "ComparisonClaimFa",
        "CtaTextFa"
    ];

    public static byte[] BuildTemplateCsvBytes()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", ExpectedHeaders));
        sb.AppendLine(CsvRow(
            "Wire-Mesh Laminated Glass",
            "شیشه‌ی سیمی",
            "Glass",
            "durability",
            "این شیشه با بقیه فرق داره!",
            "۱۰ برابر مقاوم‌تر از شیشه‌ی معمولی، بدون ریزش موقع شکستن",
            "ایده‌آل برای درهای کابینت، کمد و پارتیشن کشویی",
            "لوکس کردن فضاهای تجاری، لابی و طراحی داخلی مدرن",
            "تفاوت شفافیت و استحکام با شیشه ساده",
            "برای دیدن نوآوری‌های متریال و طراحی داخلی پیج ما رو دنبال کن"));
        sb.AppendLine(CsvRow(
            "Bookmatched Calacatta Marble",
            "سنگ مرمر کالاکاتا بوک‌مچ",
            "StoneAndMarble",
            "discovery",
            "رگه‌های طبیعی که فضا رو زنده می‌کنه",
            "مقاومت بالا در برابر رطوبت و سایش در لابی‌ها",
            "مناسب دیوار تی‌وی‌وال، کانتر جزیره و لابی لوکس",
            "حس اقامتگاه‌های پنج‌ستاره در خانه شما",
            "مقایسه رگه‌های طبیعی با طرح‌های چاپی مصنوعی",
            "برای مشاوره انتخاب سنگ مناسب پیج رو فالو کن"));
        sb.AppendLine(CsvRow(
            "Fluted Walnut Thermowood",
            "ترموود شیاردار گردو",
            "WoodAndFluted",
            "transformation",
            "دیوار ساده رو توی یک روز متحول کن",
            "ضد رطوبت و مقاوم در برابر تغییر رنگ و تاب‌برداشتن",
            "اجرای سریع برای پشت تلویزیون، اتاق خواب و کافی‌شاپ",
            "گرمای چوب طبیعی با نورپردازی خطی مخفی",
            "تفاوت بافت واقعی چوب با روکش PVC",
            "برای استعلام قیمت و متراژ دایرکت بدید"));

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var result = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
        return result;
    }

    public static List<List<string>> ParseCsv(string content)
    {
        if (content.Length > 0 && content[0] == '\uFEFF')
            content = content[1..];

        var rows = new List<List<string>>();
        var currentRow = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                }
                else if (ch == '\r')
                {
                    if (i + 1 < content.Length && content[i + 1] == '\n') i++;
                    currentRow.Add(field.ToString());
                    field.Clear();
                    if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
                        rows.Add(currentRow);
                    currentRow = [];
                }
                else if (ch == '\n')
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                    if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
                        rows.Add(currentRow);
                    currentRow = [];
                }
                else
                {
                    field.Append(ch);
                }
            }
        }

        if (field.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(field.ToString());
            if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
                rows.Add(currentRow);
        }

        return rows;
    }

    private static string CsvRow(params string[] fields) =>
        string.Join(",", fields.Select(f =>
        {
            if (f.Contains(',') || f.Contains('"') || f.Contains('\n') || f.Contains('\r'))
                return $"\"{f.Replace("\"", "\"\"")}\"";
            return f;
        }));
}
