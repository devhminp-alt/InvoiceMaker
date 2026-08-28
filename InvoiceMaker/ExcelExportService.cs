using ClosedXML.Excel;
using InvoiceMaker.Models;
using System;
using System.Linq;

namespace InvoiceMaker.Services
{
    public class ExcelExportService
    {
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
                if (printableItems.Count > 5)
                    throw new InvalidOperationException("현재 Invoice 양식은 상세 항목을 최대 5개까지 출력할 수 있습니다. 서비스 항목을 확인해 주세요.");

                // 헤더
                ws.Cell("J9").Value = invoice.InvoiceDate;               // Fecha de la factura
                ws.Cell("C7").Value = invoice.ClientName ?? string.Empty;
                ws.Cell("I10").Value = invoice.ExchangeRate;              // 1 USD = MXN (환율)
                ws.Cell("J10").Value = invoice.ExchangeRateKrw;              // 1 USD = KRW (환율)
                ws.Cell("G8").Value = $"N0. de factura:{(string.IsNullOrWhiteSpace(invoice.InvoiceNo) ? invoice.InvoiceDate.ToString("yyMMdd") : invoice.InvoiceNo)}"; // StaySync Invoice 번호 우선
                ws.Cell("G10").Value = $"{invoice.InvoiceDate.ToString("yyMMdd")}\n기준 환율";

                int topRow = 12;  // 위 인보이스 시작
                int bottomRow = 35;  // 아래 인보이스 시작

                ws.Range("A12:J16").Clear(XLClearOptions.Contents);
                ws.Range("A35:J39").Clear(XLClearOptions.Contents);

                foreach (var item in printableItems)
                {
                    // ===== 위 인보이스 (직접 값 입력) =====
                    ws.Cell($"A{topRow}").Value = item.StartDate;
                    ws.Cell($"C{topRow}").Value = item.EndDate;
                    ws.Cell($"D{topRow}").Value = item.RoomNumber ?? string.Empty;

                    var desc = string.IsNullOrWhiteSpace(item.Description)
                        ? item.ItemType
                        : item.Description;
                    ws.Cell($"E{topRow}").Value = desc ?? string.Empty;

                    ws.Cell($"F{topRow}").Value = item.UnitPrice;
                    ws.Cell($"G{topRow}").Value = item.Quantity;
                    ws.Cell($"H{topRow}").Value = item.Days;

                    // I: USD 금액 (엑셀 수식)
                    ws.Cell($"I{topRow}").FormulaA1 = $"=F{topRow}*G{topRow}*H{topRow}";
                    // J: Peso 금액
                    ws.Cell($"J{topRow}").FormulaA1 = $"=I{topRow}*$I$10";

                    // ===== 아래 인보이스 (위 셀 참조) =====
                    ws.Cell($"A{bottomRow}").FormulaA1 = $"=A{topRow}";
                    ws.Cell($"B{bottomRow}").FormulaA1 = $"=B{topRow}";
                    ws.Cell($"C{bottomRow}").FormulaA1 = $"=C{topRow}";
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

                workbook.SaveAs(outputPath);
            }
        }

        private static void ApplyFeeSummary(IXLWorksheet ws, Invoice invoice, int row)
        {
            var fees = invoice.FeeBreakdown ?? new InvoiceFeeBreakdown();
            var subtotal = invoice.ExpectedSubtotalUsd ?? invoice.ItemSubtotalUsd;
            var vat = fees.Vat?.Amount ?? 0m;
            var card = fees.CardFee?.Amount ?? 0m;
            var exchange = fees.ExchangeFee?.Amount ?? 0m;
            var total = invoice.ExpectedTotalUsd ?? Math.Round(subtotal + vat + card + exchange, 2);

            var labels = new[] { "Subtotal", "IVA (16%)", "카드 수수료 (3.5%)", "원화 환전 수수료 (3%)", "TOTAL USD" };
            var amounts = new[] { subtotal, vat, card, exchange, total };
            for (var offset = 0; offset < labels.Length; offset++)
            {
                ws.Cell(row + offset, 6).Value = labels[offset];
                ws.Cell(row + offset, 9).Value = amounts[offset];
                ws.Cell(row + offset, 10).FormulaA1 = $"=I{row + offset}*$I$10";
            }
            // The template's fifth summary row used to show a rounded KRW
            // conversion. It now carries the canonical USD grand total.
            ws.Cell(row + 4, 9).Style.NumberFormat.Format = "\"US$\" #,##0.00";
        }
    }
}
