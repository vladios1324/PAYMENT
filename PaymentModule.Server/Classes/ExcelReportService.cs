using ClosedXML.Excel;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace PaymentModule.Server.Classes;

public record DebtorReportRow(
    uint ResidentId,
    string FullName,
    string GroupName,
    string TariffName,
    decimal TotalCharged,
    decimal TotalPaid,
    decimal Debt);

public record MonthlySummaryRow(
    uint ResidentId,
    string FullName,
    string GroupName,
    string TariffName,
    decimal MonthCharged,
    decimal MonthPaidVerified,
    decimal MonthPaidPending,
    decimal TotalDebt);

public class ExcelReportService
{
    public byte[] BuildDebtorsXlsx(List<DebtorReportRow> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Должники");

        ws.Cell(1, 1).Value = $"Ведомость должников общежития на {DateTime.Now:dd.MM.yyyy}";
        ws.Range(1, 1, 1, 7).Merge().Style.Font.SetBold().Font.SetFontSize(13);

        var headers = new[] { "ID жильца", "ФИО", "Группа", "Тариф", "Начислено, ₽", "Оплачено, ₽", "Долг, ₽" };
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#2563EB");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        int rowIdx = 4;
        foreach (var r in rows)
        {
            ws.Cell(rowIdx, 1).Value = r.ResidentId;
            ws.Cell(rowIdx, 2).Value = r.FullName;
            ws.Cell(rowIdx, 3).Value = r.GroupName;
            ws.Cell(rowIdx, 4).Value = r.TariffName;
            ws.Cell(rowIdx, 5).Value = r.TotalCharged;
            ws.Cell(rowIdx, 6).Value = r.TotalPaid;
            ws.Cell(rowIdx, 7).Value = r.Debt;

            ws.Range(rowIdx, 5, rowIdx, 7).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(rowIdx, 7).Style.Font.FontColor = XLColor.FromHtml("#DC2626");
            ws.Cell(rowIdx, 7).Style.Font.Bold = true;
            rowIdx++;
        }

        ws.Cell(rowIdx, 4).Value = "ИТОГО:";
        ws.Cell(rowIdx, 4).Style.Font.Bold = true;
        ws.Cell(rowIdx, 5).Value = rows.Sum(x => x.TotalCharged);
        ws.Cell(rowIdx, 6).Value = rows.Sum(x => x.TotalPaid);
        ws.Cell(rowIdx, 7).Value = rows.Sum(x => x.Debt);
        ws.Range(rowIdx, 4, rowIdx, 7).Style.Font.Bold = true;
        ws.Range(rowIdx, 5, rowIdx, 7).Style.NumberFormat.Format = "#,##0.00";
        ws.Range(rowIdx, 1, rowIdx, 7).Style.Fill.BackgroundColor = XLColor.FromHtml("#EFF6FF");

        ws.Range(3, 1, rowIdx, 7).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        ws.Range(3, 1, rowIdx, 7).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] BuildDebtorsCsv(List<DebtorReportRow> rows)
    {
        var ru = CultureInfo.GetCultureInfo("ru-RU");
        var sb = new StringBuilder();
        sb.AppendLine("ID жильца;ФИО;Группа;Тариф;Начислено;Оплачено;Долг");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(';',
                r.ResidentId,
                Csv(r.FullName),
                Csv(r.GroupName),
                Csv(r.TariffName),
                r.TotalCharged.ToString("F2", ru),
                r.TotalPaid.ToString("F2", ru),
                r.Debt.ToString("F2", ru)));
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public byte[] BuildMonthlySummaryXlsx(int year, int month, List<MonthlySummaryRow> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"Сводка_{year}_{month:D2}");

        ws.Cell(1, 1).Value = $"Сводная ведомость начислений и оплат за {month:D2}.{year}";
        ws.Range(1, 1, 1, 8).Merge().Style.Font.SetBold().Font.SetFontSize(13);

        var headers = new[]
        {
            "ID жильца", "ФИО", "Группа", "Тариф",
            "Начислено за мес., ₽", "Оплачено (подтв.), ₽", "На проверке, ₽", "Общий долг, ₽"
        };
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#2563EB");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }

        int rowIdx = 4;
        foreach (var r in rows)
        {
            ws.Cell(rowIdx, 1).Value = r.ResidentId;
            ws.Cell(rowIdx, 2).Value = r.FullName;
            ws.Cell(rowIdx, 3).Value = r.GroupName;
            ws.Cell(rowIdx, 4).Value = r.TariffName;
            ws.Cell(rowIdx, 5).Value = r.MonthCharged;
            ws.Cell(rowIdx, 6).Value = r.MonthPaidVerified;
            ws.Cell(rowIdx, 7).Value = r.MonthPaidPending;
            ws.Cell(rowIdx, 8).Value = r.TotalDebt;

            ws.Range(rowIdx, 5, rowIdx, 8).Style.NumberFormat.Format = "#,##0.00";
            if (r.TotalDebt > 0)
                ws.Cell(rowIdx, 8).Style.Font.FontColor = XLColor.FromHtml("#DC2626");
            rowIdx++;
        }

        ws.Cell(rowIdx, 4).Value = "ИТОГО:";
        ws.Cell(rowIdx, 5).Value = rows.Sum(x => x.MonthCharged);
        ws.Cell(rowIdx, 6).Value = rows.Sum(x => x.MonthPaidVerified);
        ws.Cell(rowIdx, 7).Value = rows.Sum(x => x.MonthPaidPending);
        ws.Cell(rowIdx, 8).Value = rows.Sum(x => Math.Max(0, x.TotalDebt));
        ws.Range(rowIdx, 4, rowIdx, 8).Style.Font.Bold = true;
        ws.Range(rowIdx, 5, rowIdx, 8).Style.NumberFormat.Format = "#,##0.00";
        ws.Range(rowIdx, 1, rowIdx, 8).Style.Fill.BackgroundColor = XLColor.FromHtml("#EFF6FF");

        ws.Range(3, 1, rowIdx, 8).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        ws.Range(3, 1, rowIdx, 8).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] BuildMonthlySummaryCsv(int year, int month, List<MonthlySummaryRow> rows)
    {
        var ru = CultureInfo.GetCultureInfo("ru-RU");
        var sb = new StringBuilder();
        sb.AppendLine("ID жильца;ФИО;Группа;Тариф;Начислено за мес.;Оплачено (подтв.);На проверке;Общий долг");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(';',
                r.ResidentId,
                Csv(r.FullName),
                Csv(r.GroupName),
                Csv(r.TariffName),
                r.MonthCharged.ToString("F2", ru),
                r.MonthPaidVerified.ToString("F2", ru),
                r.MonthPaidPending.ToString("F2", ru),
                r.TotalDebt.ToString("F2", ru)));
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static string Csv(string value)
    {
        if (value.Contains(';') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }
}