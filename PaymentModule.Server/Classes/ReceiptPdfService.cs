using System.Globalization;
using System.Text;
using PaymentModule.Server.Models;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PaymentModule.Server.Classes;

public class ReceiptPdfService
{
    private readonly IConfiguration _config;

    public ReceiptPdfService(IConfiguration config)
    {
        _config = config;
    }

    public byte[] GenerateReceiptPdf(Charge charge, string fullName, string? groupName, string tariffName)
    {
        var req = _config.GetSection("PaymentRequisites");
        var orgName = req["Name"] ?? "МИНФИН ПЕРМСКОГО КРАЯ (КГАПОУ АВИАТЕХНИКУМ, Л/С 308300409)";
        var personalAcc = req["PersonalAcc"] ?? "03224643570000005600";
        var bankName = req["BankName"] ?? "ОКЦ № 3 УГУ БАНКА РОССИИ//УФК ПО ПЕРМСКОМУ КРАЮ Г ПЕРМЬ";
        var bic = req["BIC"] ?? "015773997";
        var correspAcc = req["CorrespAcc"] ?? "40102810145370000048";
        var inn = req["PayeeINN"] ?? "5902290441";
        var kpp = req["KPP"] ?? "590201001";
        var cbc = req["CBC"] ?? "00000000000000000131";
        var oktmo = req["OKTMO"] ?? "57701001";

        var totalAmount = charge.RentAmount + charge.UtilitiesAmount;
        var sumKopecks = (long)Math.Round(totalAmount * 100m, MidpointRounding.AwayFromZero);
        var periodLabel = $"{charge.PeriodStart:dd.MM.yyyy} — {charge.PeriodEnd:dd.MM.yyyy}";
        var purpose = $"Оплата проживания в общежитии за период {periodLabel} ({fullName}, начисление №{charge.Id})";

        var qrPayload = BuildSt00012Payload(
            orgName, personalAcc, bankName, bic, correspAcc,
            inn, kpp, cbc, oktmo, fullName, purpose, sumKopecks);

        var qrBytes = GenerateQrPng(qrPayload);
        var ru = CultureInfo.GetCultureInfo("ru-RU");

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.5f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily("Arial"));

                page.Header().Column(col =>
                {
                    col.Item().Text("КВИТАНЦИЯ НА ОПЛАТУ ПРОЖИВАНИЯ В ОБЩЕЖИТИИ")
                        .FontSize(14).Bold().FontColor("#1D4ED8");
                    col.Item().PaddingTop(3).Text($"Счёт № {charge.Id} от {charge.PeriodStart:dd.MM.yyyy} | Срок оплаты до: {charge.DueDate:dd.MM.yyyy}")
                        .FontSize(10).FontColor("#4B5563");
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor("#D1D5DB");
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(12);

                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Spacing(4);
                            left.Item().Text("Реквизиты получателя платежа").FontSize(11).Bold();
                            left.Item().Text($"Получатель: {orgName}");
                            left.Item().Text($"ИНН: {inn}   КПП: {kpp}");
                            left.Item().Text($"Расчётный счёт: {personalAcc}");
                            left.Item().Text($"Банк получателя: {bankName}");
                            left.Item().Text($"БИК: {bic}   Корр. счёт: {correspAcc}");
                            left.Item().Text($"КБК: {cbc}   ОКТМО: {oktmo}");
                        });

                        row.ConstantItem(150).AlignRight().Column(right =>
                        {
                            right.Item().Width(140).Image(qrBytes);
                            right.Item().PaddingTop(4).AlignCenter()
                                .Text("Сканируйте в приложении банка\n(ГОСТ Р 56042-2014)")
                                .FontSize(8).FontColor("#6B7280");
                        });
                    });

                    col.Item().Border(1).BorderColor("#D1D5DB").Background("#F9FAFB").Padding(10).Column(payer =>
                    {
                        payer.Spacing(3);
                        payer.Item().Text("Данные плательщика").FontSize(11).Bold();
                        payer.Item().Text($"ФИО жильца: {fullName}" + (string.IsNullOrWhiteSpace(groupName) ? "" : $" (группа {groupName})"));
                        payer.Item().Text($"Тариф: {tariffName}");
                        payer.Item().Text($"Расчётный период: {periodLabel} (дней: {charge.DaysCount ?? 0})");
                        payer.Item().Text($"Назначение платежа: {purpose}");
                    });

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(4);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(2);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background("#2563EB").Padding(7).Text("Вид начисления").Bold().FontColor("#FFFFFF");
                            header.Cell().Background("#2563EB").Padding(7).Text("Период").Bold().FontColor("#FFFFFF");
                            header.Cell().Background("#2563EB").Padding(7).AlignRight().Text("Сумма, руб.").Bold().FontColor("#FFFFFF");
                        });

                        table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(7).Text("Плата за пользование жилым помещением (наём)");
                        table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(7).Text(periodLabel);
                        table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(7).AlignRight().Text(charge.RentAmount.ToString("N2", ru));

                        table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(7).Text("Коммунальные услуги");
                        table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(7).Text(periodLabel);
                        table.Cell().BorderBottom(0.5f).BorderColor("#E5E7EB").Padding(7).AlignRight().Text(charge.UtilitiesAmount.ToString("N2", ru));

                        table.Cell().Background("#EFF6FF").Padding(8).Text("ИТОГО К ОПЛАТЕ").Bold();
                        table.Cell().Background("#EFF6FF").Padding(8).Text($"до {charge.DueDate:dd.MM.yyyy}").Bold();
                        table.Cell().Background("#EFF6FF").Padding(8).AlignRight().Text($"{totalAmount.ToString("N2", ru)} ₽").Bold().FontColor("#1D4ED8");
                    });

                    col.Item().PaddingTop(8).Text("Примечание: после оплаты загрузите фото или PDF-чек в личном кабинете модуля оплаты общежития для подтверждения бухгалтерией.")
                        .FontSize(9).FontColor("#6B7280");
                });

                page.Footer().AlignRight().Text($"Сформировано автоматически {DateTime.Now:dd.MM.yyyy HH:mm}")
                    .FontSize(8).FontColor("#9CA3AF");
            });
        }).GeneratePdf();

        return pdfBytes;
    }

    private static string BuildSt00012Payload(
        string name,
        string personalAcc,
        string bankName,
        string bic,
        string correspAcc,
        string inn,
        string kpp,
        string cbc,
        string oktmo,
        string fullName,
        string purpose,
        long sumKopecks)
    {
        var sb = new StringBuilder("ST00012");
        sb.Append("|Name=").Append(Sanitize(name));
        sb.Append("|PersonalAcc=").Append(Sanitize(personalAcc));
        sb.Append("|BankName=").Append(Sanitize(bankName));
        sb.Append("|BIC=").Append(Sanitize(bic));
        sb.Append("|CorrespAcc=").Append(Sanitize(correspAcc));
        sb.Append("|PayeeINN=").Append(Sanitize(inn));
        sb.Append("|KPP=").Append(Sanitize(kpp));
        sb.Append("|CBC=").Append(Sanitize(cbc));
        sb.Append("|OKTMO=").Append(Sanitize(oktmo));

        var nameParts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (nameParts.Length >= 1) sb.Append("|LastName=").Append(Sanitize(nameParts[0]));
        if (nameParts.Length >= 2) sb.Append("|FirstName=").Append(Sanitize(nameParts[1]));
        if (nameParts.Length >= 3) sb.Append("|MiddleName=").Append(Sanitize(nameParts[2]));

        sb.Append("|Purpose=").Append(Sanitize(purpose));
        sb.Append("|Sum=").Append(sumKopecks);
        return sb.ToString();
    }

    private static string Sanitize(string value) => value.Replace("|", " ").Trim();

    private static byte[] GenerateQrPng(string payload)
    {
        using var qrGenerator = new QRCodeGenerator();
        using var qrData = qrGenerator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var qrCode = new PngByteQRCode(qrData);
        return qrCode.GetGraphic(8);
    }
}