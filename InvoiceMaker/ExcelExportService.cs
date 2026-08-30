using ClosedXML.Excel;
using InvoiceMaker.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace InvoiceMaker.Services
{
    public class ExcelExportService
    {
        private const int TemplateLineCapacity = 5;
        private const int VisibleLinesBeforeAggregate = TemplateLineCapacity - 1;
        private const string DetailSheetBaseName = "StaySync Detail";
        private readonly string _templatePath;

        public ExcelExportService(string templatePath)
        {
            _templatePath = templatePath;
        }

        public void Export(Invoice invoice, string outputPath)
        {
            using (var workbook = new XLWorkbook(_templatePath))
            {
                var ws = workbook.Worksheet(1);

                var printableItems = invoice.Items.Where(item => !(item.Days == 0 &&
                    item.Quantity == 0 && item.UnitPrice == 0 &&
                    string.IsNullOrWhiteSpace(item.Description) && string.IsNullOrWhiteSpace(item.ItemType))).ToList();
                string detailSheetName = null;
                if (printableItems.Count > TemplateLineCapacity)
                    detailSheetName = GetUniqueWorksheetName(workbook, DetailSheetBaseName);
                var templateLines = BuildTemplateLines(printableItems, detailSheetName);

                // 헤더
                ws.Cell("J9").Value = invoice.InvoiceDate;               // Fecha de la factura
                ws.Cell("C7").Value = invoice.ClientName ?? string.Empty;
                ws.Cell("I10").Value = invoice.ExchangeRate;              // 1 USD = MXN (환율)
                ws.Cell("J10").Value = invoice.ExchangeRateKrw;              // 1 USD = KRW (환율)
                ws.Cell("G8").Value = $"N0. de factura:{(string.IsNullOrWhiteSpace(invoice.InvoiceNo) ? invoice.InvoiceDate.ToString("yyMMdd") : invoice.InvoiceNo)}"; // StaySync Invoice 번호 우선
                ws.Cell("G10").Value = $"{invoice.InvoiceDate.ToString("yyMMdd")}\n기준 환율";

                int topRow = 12;  // 위 인보이스 시작
                int bottomRow = 35;  // 아래 인보이스 시작
                var conversion = ResolveConversionColumn(invoice);

                ws.Range("A12:J16").Clear(XLClearOptions.Contents);
                ws.Range("A35:J39").Clear(XLClearOptions.Contents);

                foreach (var item in templateLines)
                {
                    // ===== 위 인보이스 (직접 값 입력) =====
                    if (item.StartDate.HasValue)
                        ws.Cell($"A{topRow}").Value = item.StartDate.Value;
                    if (item.EndDate.HasValue)
                        ws.Cell($"C{topRow}").Value = item.EndDate.Value;
                    if (!string.IsNullOrWhiteSpace(item.RoomNumber))
                        ws.Cell($"D{topRow}").Value = item.RoomNumber;

                    var desc = string.IsNullOrWhiteSpace(item.Description)
                        ? item.ItemType
                        : item.Description;
                    ws.Cell($"E{topRow}").Value = desc ?? string.Empty;

                    ws.Cell($"F{topRow}").Value = item.UnitPrice;
                    ws.Cell($"G{topRow}").Value = item.Quantity;
                    ws.Cell($"H{topRow}").Value = item.Days;

                    // I: USD 금액 (엑셀 수식)
                    var discountPercent = item.DiscountPercent.ToString(CultureInfo.InvariantCulture);
                    ws.Cell($"I{topRow}").FormulaA1 = $"=ROUND(F{topRow}*G{topRow}*H{topRow}*MAX(0,1-{discountPercent}/100),2)";
                    // J: 결제 통화 기준 환산 금액 (KRW 또는 legacy MXN)
                    ws.Cell($"J{topRow}").FormulaA1 = conversion.BuildFormula($"I{topRow}");
                    ws.Cell($"J{topRow}").Style.NumberFormat.Format = conversion.NumberFormat;

                    // ===== 아래 인보이스 (위 셀 참조) =====
                    if (item.StartDate.HasValue)
                        ws.Cell($"A{bottomRow}").FormulaA1 = $"=A{topRow}";
                    if (item.EndDate.HasValue)
                        ws.Cell($"C{bottomRow}").FormulaA1 = $"=C{topRow}";
                    if (!string.IsNullOrWhiteSpace(item.RoomNumber))
                        ws.Cell($"D{bottomRow}").FormulaA1 = $"=D{topRow}";
                    ws.Cell($"E{bottomRow}").FormulaA1 = $"=E{topRow}";
                    ws.Cell($"F{bottomRow}").FormulaA1 = $"=F{topRow}";
                    ws.Cell($"G{bottomRow}").FormulaA1 = $"=G{topRow}";
                    ws.Cell($"H{bottomRow}").FormulaA1 = $"=H{topRow}";
                    ws.Cell($"I{bottomRow}").FormulaA1 = $"=I{topRow}";
                    ws.Cell($"J{bottomRow}").FormulaA1 = $"=J{topRow}";

                    topRow++;
                    bottomRow++;
                }

                ApplyFeeSummary(ws, invoice, 17);
                ApplyFeeSummary(ws, invoice, 40);

                if (detailSheetName != null)
                    AddDetailWorksheet(workbook, detailSheetName, printableItems);

                workbook.RecalculateAllFormulas();
                workbook.SaveAs(outputPath);
            }
        }

        private static IReadOnlyList<PrintableInvoiceLine> BuildTemplateLines(
            IReadOnlyList<InvoiceItem> items,
            string detailSheetName)
        {
            if (items.Count <= TemplateLineCapacity)
            {
                return items
                    .Select(PrintableInvoiceLine.FromItem)
                    .ToList();
            }

            var result = items
                .Take(VisibleLinesBeforeAggregate)
                .Select(PrintableInvoiceLine.FromItem)
                .ToList();
            var overflowItems = items.Skip(VisibleLinesBeforeAggregate).ToList();
            result.Add(new PrintableInvoiceLine
            {
                Description = $"기타 {overflowItems.Count}개 ({detailSheetName} 참조)",
                UnitPrice = InvoiceRounding.Usd(overflowItems.Sum(item => item.AmountUsd)),
                Quantity = 1,
                Days = 1,
                DiscountPercent = 0m
            });
            return result;
        }

        private static string GetUniqueWorksheetName(XLWorkbook workbook, string baseName)
        {
            var candidate = baseName;
            var suffix = 2;
            while (workbook.Worksheets.Any(sheet => string.Equals(sheet.Name, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                candidate = $"{baseName} {suffix}";
                suffix++;
            }
            return candidate;
        }

        private static void AddDetailWorksheet(
            XLWorkbook workbook,
            string sheetName,
            IReadOnlyList<InvoiceItem> items)
        {
            var ws = workbook.Worksheets.Add(sheetName);
            var headers = new[]
            {
                "No.", "시작일", "종료일", "객실", "항목", "설명",
                "단가 USD", "수량", "일수", "할인 %", "금액 USD"
            };
            for (var column = 1; column <= headers.Length; column++)
                ws.Cell(1, column).Value = headers[column - 1];

            for (var index = 0; index < items.Count; index++)
            {
                var row = index + 2;
                var item = items[index];
                ws.Cell(row, 1).Value = index + 1;
                if (item.StartDate.HasValue)
                    ws.Cell(row, 2).Value = item.StartDate.Value;
                if (item.EndDate.HasValue)
                    ws.Cell(row, 3).Value = item.EndDate.Value;
                if (!string.IsNullOrWhiteSpace(item.RoomNumber))
                    ws.Cell(row, 4).Value = item.RoomNumber;
                if (!string.IsNullOrWhiteSpace(item.ItemType))
                    ws.Cell(row, 5).Value = item.ItemType;
                if (!string.IsNullOrWhiteSpace(item.Description))
                    ws.Cell(row, 6).Value = item.Description;
                ws.Cell(row, 7).Value = item.UnitPrice;
                ws.Cell(row, 8).Value = item.Quantity;
                ws.Cell(row, 9).Value = item.Days;
                ws.Cell(row, 10).Value = item.DiscountPercent;
                ws.Cell(row, 11).Value = item.AmountUsd;
            }

            var lastRow = items.Count + 1;
            ws.SheetView.FreezeRows(1);
            ws.Range(1, 1, 1, headers.Length).Style.Font.Bold = true;
            ws.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAF7");
            ws.Range(2, 2, lastRow, 3).Style.DateFormat.Format = "yyyy-mm-dd";
            ws.Range(2, 7, lastRow, 7).Style.NumberFormat.Format = "\"US$\" #,##0.00";
            ws.Range(2, 10, lastRow, 10).Style.NumberFormat.Format = "0.00";
            ws.Range(2, 11, lastRow, 11).Style.NumberFormat.Format = "\"US$\" #,##0.00";
            ws.Range(1, 1, lastRow, headers.Length).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            ws.Range(1, 1, lastRow, headers.Length).Style.Border.InsideBorder = XLBorderStyleValues.Hair;
            ws.Columns(1, headers.Length).AdjustToContents();
            ws.Column(1).Width = Math.Max(ws.Column(1).Width, 6);
            ws.Column(2).Width = Math.Max(ws.Column(2).Width, 12);
            ws.Column(3).Width = Math.Max(ws.Column(3).Width, 12);
            ws.Column(4).Width = Math.Max(ws.Column(4).Width, 10);
            ws.Column(5).Width = Math.Min(Math.Max(ws.Column(5).Width, 12), 28);
            ws.Column(7).Width = Math.Max(ws.Column(7).Width, 14);
            ws.Column(8).Width = Math.Max(ws.Column(8).Width, 8);
            ws.Column(9).Width = Math.Max(ws.Column(9).Width, 8);
            ws.Column(10).Width = Math.Max(ws.Column(10).Width, 10);
            ws.Column(11).Width = Math.Max(ws.Column(11).Width, 14);
            if (ws.Column(6).Width > 48)
            {
                ws.Column(6).Width = 48;
                ws.Column(6).Style.Alignment.WrapText = true;
            }
        }

        private static void ApplyFeeSummary(IXLWorksheet ws, Invoice invoice, int row)
        {
            var fees = invoice.FeeBreakdown ?? new InvoiceFeeBreakdown();
            var conversion = ResolveConversionColumn(invoice);
            var subtotal = invoice.ExpectedSubtotalUsd ?? invoice.ItemSubtotalUsd;
            // IVA와 카드 수수료는 기존 FacturaTemplate의 전용 행을 사용한다.
            // 선택하지 않은 수수료는 템플릿의 기본 수식이 다시 계산하지 않도록
            // 저장된 Amount와 관계없이 명시적으로 0을 쓴다.
            var vat = fees.Vat?.Applied == true ? fees.Vat.Amount : 0m;
            var card = fees.CardFee?.Applied == true ? fees.CardFee.Amount : 0m;
            // 원화 환전 수수료의 기존 표시·계산 경로는 변경하지 않는다.
            var exchange = fees.ExchangeFee?.Amount ?? 0m;
            var total = invoice.ExpectedTotalUsd ?? InvoiceRounding.Usd(subtotal + vat + card + exchange);

            var labels = new[] { "Subtotal", "IVA(16%)", "수수료(3.5%)", "원화 환전 수수료 (3%)", "TOTAL USD" };
            var amounts = new[] { subtotal, vat, card, exchange, total };

            // The legacy template merges the final conversion cells (I:J).
            // Unmerge only that deterministic total row before any write so
            // canonical USD and the selected converted currency remain visible.
            ws.Range(row + 4, 9, row + 4, 10).Unmerge();
            for (var offset = 0; offset < labels.Length; offset++)
            {
                // 기존 양식의 IVA/카드 수수료 문구와 스타일을 그대로 보존한다.
                if (offset > 2 || ws.Cell(row + offset, 6).IsEmpty())
                    ws.Cell(row + offset, 6).Value = labels[offset];
                ws.Cell(row + offset, 9).Value = amounts[offset];
                ws.Cell(row + offset, 10).FormulaA1 = conversion.BuildFormula($"I{row + offset}");
                ws.Cell(row + offset, 9).Style.NumberFormat.Format = "\"US$\" #,##0.00";
                ws.Cell(row + offset, 10).Style.NumberFormat.Format = conversion.NumberFormat;
            }

            ws.Cell(row + 4, 9).Value = total;
            ws.Cell(row + 4, 10).FormulaA1 = conversion.BuildFormula($"I{row + 4}");
        }

        private static ConversionColumn ResolveConversionColumn(Invoice invoice)
        {
            var useKrw = string.Equals(
                invoice.FeeBreakdown?.PaymentCurrency,
                "KRW",
                StringComparison.OrdinalIgnoreCase);
            return useKrw
                ? new ConversionColumn("$J$10", "\"KRW\" #,##0", 0)
                : new ConversionColumn("$I$10", "\"MXN\" #,##0.00", 2);
        }

        private sealed class PrintableInvoiceLine
        {
            public DateTime? StartDate { get; set; }
            public DateTime? EndDate { get; set; }
            public string RoomNumber { get; set; }
            public string ItemType { get; set; }
            public string Description { get; set; }
            public decimal UnitPrice { get; set; }
            public int Quantity { get; set; }
            public int Days { get; set; }
            public decimal DiscountPercent { get; set; }

            public static PrintableInvoiceLine FromItem(InvoiceItem item)
            {
                return new PrintableInvoiceLine
                {
                    StartDate = item.StartDate,
                    EndDate = item.EndDate,
                    RoomNumber = item.RoomNumber,
                    ItemType = item.ItemType,
                    Description = item.Description,
                    UnitPrice = item.UnitPrice,
                    Quantity = item.Quantity,
                    Days = item.Days,
                    DiscountPercent = item.DiscountPercent
                };
            }
        }

        private sealed class ConversionColumn
        {
            public ConversionColumn(string rateCellReference, string numberFormat, int roundingDigits)
            {
                RateCellReference = rateCellReference;
                NumberFormat = numberFormat;
                RoundingDigits = roundingDigits;
            }

            public string RateCellReference { get; }
            public string NumberFormat { get; }
            public int RoundingDigits { get; }

            public string BuildFormula(string usdCellReference)
            {
                return $"=ROUND({usdCellReference}*{RateCellReference},{RoundingDigits})";
            }
        }
    }
}
