using ClosedXML.Excel;
using InvoiceMaker.Models;
using InvoiceMaker.Services;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace InvoiceMaker.ExportSmoke
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var outputDirectory = args.Length > 0
                ? Path.GetFullPath(args[0])
                : Path.Combine(Path.GetTempPath(), "staysync-invoice-export-smoke");
            Directory.CreateDirectory(outputDirectory);

            var templatePath = Path.Combine(outputDirectory, "synthetic-template.xlsx");
            var outputPath = Path.Combine(outputDirectory, "invoice-export-smoke.xlsx");
            CreateSyntheticTemplate(templatePath);

            var invoice = CreateRepresentativeInvoice();
            new ExcelExportService(templatePath).Export(invoice, outputPath);
            VerifyExport(outputPath, invoice);

            Console.WriteLine($"PASS output={outputPath}");
            return 0;
        }

        private static void CreateSyntheticTemplate(string templatePath)
        {
            using (var workbook = new XLWorkbook())
            {
                var ws = workbook.Worksheets.Add("Invoice");
                ws.Columns(1, 10).Width = 12;
                ws.Column(5).Width = 28;

                foreach (var row in Enumerable.Range(12, 5).Concat(Enumerable.Range(35, 5)))
                {
                    ws.Range(row, 1, row, 10).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    ws.Range(row, 1, row, 10).Style.Border.InsideBorder = XLBorderStyleValues.Hair;
                    ws.Cell(row, 1).Style.DateFormat.Format = "yyyy-mm-dd";
                    ws.Cell(row, 3).Style.DateFormat.Format = "yyyy-mm-dd";
                }

                foreach (var row in Enumerable.Range(17, 5).Concat(Enumerable.Range(40, 5)))
                    ws.Range(row, 6, row, 10).Style.Border.BottomBorder = XLBorderStyleValues.Thin;

                ws.Range("I21:J21").Merge().Value = "legacy conversion total";
                ws.Range("I44:J44").Merge().Value = "legacy conversion total";
                workbook.SaveAs(templatePath);
            }
        }

        private static Invoice CreateRepresentativeInvoice()
        {
            var invoice = new Invoice
            {
                InvoiceDate = new DateTime(2088, 2, 1),
                InvoiceNo = "MASKED-SMOKE-001",
                ClientName = "MASKED CUSTOMER",
                ExchangeRate = 17.25m,
                ExchangeRateKrw = 1400m,
                ExpectedSubtotalUsd = 260m,
                ExpectedTotalUsd = 321.52m,
                FeeBreakdown = new InvoiceFeeBreakdown
                {
                    CalculationOrder = "DISCOUNTED_SUBTOTAL>VAT>CARD_FEE>KRW_EXCHANGE_FEE",
                    PaymentMethod = "CARD",
                    PaymentCurrency = "KRW",
                    Vat = new InvoiceFeeComponent
                    {
                        Applied = true,
                        Rate = 0.16m,
                        BasisAmount = 260m,
                        Amount = 41.60m
                    },
                    CardFee = new InvoiceFeeComponent
                    {
                        Applied = true,
                        Rate = 0.035m,
                        BasisAmount = 301.60m,
                        Amount = 10.56m
                    },
                    ExchangeFee = new InvoiceFeeComponent
                    {
                        Applied = true,
                        Rate = 0.03m,
                        BasisAmount = 312.16m,
                        Amount = 9.36m
                    }
                }
            };

            invoice.Items.Add(CreateItem("객실", "TEST ROOM", "T-101", 100m, 1, 2));
            invoice.Items.Add(CreateItem("추가 인원", "EXTRA GUEST", "T-101", 20m, 1, 2));
            invoice.Items.Add(CreateItem("할인", "TEST DISCOUNT", string.Empty, -20m, 1, 1));
            invoice.Items.Add(CreateItem("서비스", "BREAKFAST", string.Empty, 10m, 2, 1));
            invoice.Items.Add(CreateItem("서비스", "AIRPORT", string.Empty, 10m, 1, 1));
            invoice.Items.Add(CreateItem("서비스", "LAUNDRY", string.Empty, 5m, 2, 1));
            return invoice;
        }

        private static InvoiceItem CreateItem(
            string itemType,
            string description,
            string roomNumber,
            decimal unitPrice,
            int quantity,
            int days)
        {
            var start = new DateTime(2088, 2, 1);
            return new InvoiceItem
            {
                ItemType = itemType,
                Description = description,
                RoomNumber = roomNumber,
                UnitPrice = unitPrice,
                Quantity = quantity,
                StartDate = start,
                EndDate = start.AddDays(days)
            };
        }

        private static void VerifyExport(string outputPath, Invoice invoice)
        {
            using (var workbook = new XLWorkbook(outputPath))
            {
                var invoiceSheet = workbook.Worksheet("Invoice");
                workbook.RecalculateAllFormulas();

                Require(!IsMerged(invoiceSheet, "I21:J21"), "top total row remains merged");
                Require(!IsMerged(invoiceSheet, "I44:J44"), "bottom total row remains merged");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I21")), invoice.ExpectedTotalUsd.Value, "top canonical USD total");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I44")), invoice.ExpectedTotalUsd.Value, "bottom canonical USD total");
                RequireClose(ReadDecimal(invoiceSheet.Cell("J21")), invoice.ExpectedTotalUsd.Value * invoice.ExchangeRateKrw, "top converted KRW total");
                RequireClose(ReadDecimal(invoiceSheet.Cell("J44")), invoice.ExpectedTotalUsd.Value * invoice.ExchangeRateKrw, "bottom converted KRW total");
                Require(invoiceSheet.Cell("J21").Style.NumberFormat.Format.Contains("KRW"), "top converted total is not labeled KRW");
                Require(invoiceSheet.Cell("J44").Style.NumberFormat.Format.Contains("KRW"), "bottom converted total is not labeled KRW");

                Require(invoiceSheet.Cell("E16").GetString().Contains("StaySync Detail"), "aggregated overflow line is not traceable");
                Require(invoiceSheet.Cell("A39").IsEmpty() && invoiceSheet.Cell("C39").IsEmpty(), "aggregate row emitted zero-value dates");
                var templateTotal = invoiceSheet.Range("I12:I16").Cells().Sum(ReadDecimal);
                RequireClose(templateTotal, invoice.ExpectedSubtotalUsd.Value, "five-line template subtotal");

                var detailSheet = workbook.Worksheets.Single(sheet => sheet.Name.StartsWith("StaySync Detail", StringComparison.Ordinal));
                Require(detailSheet.Range("A2:A7").CellsUsed().Count() == 6, "detail sheet did not retain all six source lines");
                var detailTotal = detailSheet.Range("K2:K7").Cells().Sum(ReadDecimal);
                RequireClose(detailTotal, invoice.ExpectedSubtotalUsd.Value, "detail sheet subtotal");
                Require(detailSheet.Cell("F7").GetString() == "LAUNDRY", "last service line was omitted");
                Require(detailSheet.Range("D4:D7").Cells().All(cell => string.IsNullOrEmpty(cell.GetString())), "blank room references were not preserved");
            }
        }

        private static bool IsMerged(IXLWorksheet worksheet, string rangeAddress)
        {
            return worksheet.MergedRanges.Any(range =>
                string.Equals(range.RangeAddress.ToString(), rangeAddress, StringComparison.OrdinalIgnoreCase));
        }

        private static decimal ReadDecimal(IXLCell cell)
        {
            return Convert.ToDecimal(cell.GetDouble());
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static void RequireClose(decimal actual, decimal expected, string label)
        {
            if (Math.Abs(actual - expected) > 0.01m)
            {
                throw new InvalidOperationException(
                    $"{label}: expected {expected.ToString(CultureInfo.InvariantCulture)}, actual {actual.ToString(CultureInfo.InvariantCulture)}");
            }
        }
    }
}
