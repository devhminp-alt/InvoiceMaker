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
            var krwOutputPath = Path.Combine(outputDirectory, "invoice-export-krw-smoke.xlsx");
            var mxnOutputPath = Path.Combine(outputDirectory, "invoice-export-mxn-discount-smoke.xlsx");
            CreateSyntheticTemplate(templatePath);

            var krwInvoice = CreateRepresentativeInvoice();
            new ExcelExportService(templatePath).Export(krwInvoice, krwOutputPath);
            VerifyKrwExport(krwOutputPath, krwInvoice);

            var mxnInvoice = CreatePercentageDiscountInvoice();
            new ExcelExportService(templatePath).Export(mxnInvoice, mxnOutputPath);
            VerifyDiscountAndMxnExport(mxnOutputPath, mxnInvoice);

            VerifyExistingTemplateFeeCells(outputDirectory, krwInvoice, mxnInvoice);

            VerifyDraftExchangeRateGuard();
            VerifyDraftDeletionGuard(outputDirectory);
            VerifyKoreanSaveErrorMessages();

            Console.WriteLine($"PASS outputs={krwOutputPath};{mxnOutputPath}");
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

                ws.Cell("F17").Value = "Subtotal";
                ws.Cell("F18").Value = "IVA(16%)";
                ws.Cell("F19").Value = "수수료(3.5%)";
                ws.Cell("F20").Value = "TOTAL";
                ws.Cell("F40").Value = "Subtotal";
                ws.Cell("F41").Value = "IVA(16%)";
                ws.Cell("F42").Value = "수수료(3.5%)";
                ws.Cell("F43").Value = "TOTAL USD";

                ws.Range("I21:J21").Merge();
                ws.Cell("I21").FormulaA1 = "=I20*$J$10";
                ws.Range("I44:J44").Merge();
                ws.Cell("I44").FormulaA1 = "=I21";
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
                ExchangeRateKrw = 1400.0025m,
                ExpectedSubtotalUsd = 260m,
                ExpectedPrintableSubtotalUsd = 269.36m,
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
            invoice.Items.Add(CreateItem("수수료", "원화 환전 수수료 3%", string.Empty, 9.36m, 1, 1));
            ApplyInvoiceRatesToItems(invoice);
            return invoice;
        }

        private static Invoice CreatePercentageDiscountInvoice()
        {
            var invoice = new Invoice
            {
                InvoiceDate = new DateTime(2088, 3, 1),
                InvoiceNo = "MASKED-SMOKE-002",
                ClientName = "MASKED CUSTOMER",
                ExchangeRate = 17.234125m,
                ExchangeRateKrw = 0m,
                ExpectedSubtotalUsd = 226.51m,
                ExpectedPrintableSubtotalUsd = 226.51m,
                ExpectedTotalUsd = 226.51m,
                FeeBreakdown = new InvoiceFeeBreakdown
                {
                    CalculationOrder = "DISCOUNTED_SUBTOTAL>VAT>CARD_FEE>KRW_EXCHANGE_FEE",
                    PaymentMethod = "CASH",
                    PaymentCurrency = "USD",
                    Vat = new InvoiceFeeComponent { Applied = false, Rate = 0.16m, BasisAmount = 226.51m, Amount = 0m },
                    CardFee = new InvoiceFeeComponent { Applied = false, Rate = 0.035m, BasisAmount = 226.51m, Amount = 0m },
                    ExchangeFee = new InvoiceFeeComponent { Applied = false, Rate = 0.03m, BasisAmount = 226.51m, Amount = 0m }
                }
            };

            invoice.Items.Add(CreateItem("객실", "DISCOUNTED ROOM", "T-201", 100m, 1, 2, 10m));
            invoice.Items.Add(CreateItem("추가 인원", "EXTRA GUEST", "T-201", 20m, 1, 2));
            invoice.Items.Add(CreateItem("할인", "FIXED ADJUSTMENT", string.Empty, -20m, 1, 1));
            invoice.Items.Add(CreateItem("서비스", "BREAKFAST", string.Empty, 10.005m, 1, 1));
            invoice.Items.Add(CreateItem("서비스", "AIRPORT", string.Empty, 10m, 1, 1, 25m));
            invoice.Items.Add(CreateItem("서비스", "LAUNDRY", string.Empty, 5m, 2, 1, 10m));
            ApplyInvoiceRatesToItems(invoice);
            return invoice;
        }

        private static void ApplyInvoiceRatesToItems(Invoice invoice)
        {
            foreach (var item in invoice.Items)
            {
                item.ExchangeRate = invoice.ExchangeRate;
                item.ExchangeRateKrw = invoice.ExchangeRateKrw;
            }
        }

        private static InvoiceItem CreateItem(
            string itemType,
            string description,
            string roomNumber,
            decimal unitPrice,
            int quantity,
            int days,
            decimal discountPercent = 0m)
        {
            var start = new DateTime(2088, 2, 1);
            return new InvoiceItem
            {
                ItemType = itemType,
                Description = description,
                RoomNumber = roomNumber,
                UnitPrice = unitPrice,
                Quantity = quantity,
                DiscountPercent = discountPercent,
                StartDate = start,
                EndDate = start.AddDays(days)
            };
        }

        private static void VerifyKrwExport(string outputPath, Invoice invoice)
        {
            using (var workbook = new XLWorkbook(outputPath))
            {
                var invoiceSheet = workbook.Worksheet("Invoice");
                workbook.RecalculateAllFormulas();

                Require(IsMerged(invoiceSheet, "I21:J21"), "existing top KRW conversion row was unmerged");
                Require(IsMerged(invoiceSheet, "I44:J44"), "existing bottom KRW conversion row was unmerged");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I20")), invoice.ExpectedTotalUsd.Value, "top canonical USD total");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I43")), invoice.ExpectedTotalUsd.Value, "bottom canonical USD total");
                var expectedKrw = Math.Round(invoice.ExpectedTotalUsd.Value * invoice.ExchangeRateKrw, 0, MidpointRounding.AwayFromZero);
                var existingBankKrw = invoice.ExpectedTotalUsd.Value * invoice.ExchangeRateKrw;
                RequireClose(ReadDecimal(invoiceSheet.Cell("J20")), expectedKrw, "top converted KRW total");
                RequireClose(ReadDecimal(invoiceSheet.Cell("J43")), expectedKrw, "bottom converted KRW total");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I21")), existingBankKrw, "existing top bank conversion total");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I44")), existingBankKrw, "existing bottom bank conversion total");
                Require(invoiceSheet.Cell("J20").Style.NumberFormat.Format.Contains("KRW"), "top converted total is not labeled KRW");
                Require(invoiceSheet.Cell("J43").Style.NumberFormat.Format.Contains("KRW"), "bottom converted total is not labeled KRW");
                RequireFormula(invoiceSheet.Cell("J12"), "ROUND(I12*$J$10,0)", "KRW item conversion rounding");
                RequireFormula(invoiceSheet.Cell("J20"), "ROUND(I20*$J$10,0)", "KRW total conversion rounding");
                RequireClose(ReadDecimal(invoiceSheet.Cell("J12")), 280001m, "KRW half-won rounding");
                RequireClose(invoice.Items[0].AmountKrw, 280001m, "model KRW half-won rounding");

                Require(invoiceSheet.Cell("F18").GetString() == "IVA(16%)", "top IVA template label changed");
                Require(invoiceSheet.Cell("F19").GetString() == "수수료(3.5%)", "top card-fee template label changed");
                Require(invoiceSheet.Cell("F41").GetString() == "IVA(16%)", "bottom IVA template label changed");
                Require(invoiceSheet.Cell("F42").GetString() == "수수료(3.5%)", "bottom card-fee template label changed");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I18")), invoice.FeeBreakdown.Vat.Amount, "selected top IVA amount");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I19")), invoice.FeeBreakdown.CardFee.Amount, "selected top card-fee amount");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I41")), invoice.FeeBreakdown.Vat.Amount, "selected bottom IVA amount");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I42")), invoice.FeeBreakdown.CardFee.Amount, "selected bottom card-fee amount");
                Require(invoiceSheet.Cell("F20").GetString() == "TOTAL", "existing top total label changed");
                Require(invoiceSheet.Cell("F43").GetString() == "TOTAL USD", "existing bottom total label changed");

                Require(invoiceSheet.Cell("E16").GetString().Contains("StaySync Detail"), "aggregated overflow line is not traceable");
                Require(invoiceSheet.Cell("A39").IsEmpty() && invoiceSheet.Cell("C39").IsEmpty(), "aggregate row emitted zero-value dates");
                var templateTotal = invoiceSheet.Range("I12:I16").Cells().Sum(ReadDecimal);
                RequireClose(templateTotal, invoice.ExpectedPrintableSubtotalUsd.Value, "five-line template subtotal");

                var detailSheet = workbook.Worksheets.Single(sheet => sheet.Name.StartsWith("StaySync Detail", StringComparison.Ordinal));
                Require(detailSheet.Range("A2:A8").CellsUsed().Count() == 7, "detail sheet did not retain all seven source lines");
                var detailTotal = detailSheet.Range("K2:K8").Cells().Sum(ReadDecimal);
                RequireClose(detailTotal, invoice.ExpectedPrintableSubtotalUsd.Value, "detail sheet subtotal");
                Require(detailSheet.Cell("F7").GetString() == "LAUNDRY", "last service line was omitted");
                Require(detailSheet.Cell("F8").GetString() == "원화 환전 수수료 3%", "exchange fee did not remain a detail line");
                Require(detailSheet.Range("D4:D8").Cells().All(cell => string.IsNullOrEmpty(cell.GetString())), "blank room references were not preserved");
            }
        }

        private static void VerifyDiscountAndMxnExport(string outputPath, Invoice invoice)
        {
            using (var workbook = new XLWorkbook(outputPath))
            {
                var invoiceSheet = workbook.Worksheet("Invoice");
                workbook.RecalculateAllFormulas();

                RequireClose(ReadDecimal(invoiceSheet.Cell("I12")), 180m, "direct percentage-discount line");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I15")), 10.01m, "direct USD half-cent rounding");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I16")), 16.50m, "aggregated discounted overflow line");
                RequireFormulaContains(invoiceSheet.Cell("I12"), "MAX(0,1-10/100)", "direct percentage-discount formula");
                RequireFormulaContains(invoiceSheet.Cell("I16"), "MAX(0,1-0/100)", "net aggregate formula");
                Require(invoiceSheet.Cell("E16").GetString().Contains("StaySync Detail"), "discount aggregate is not traceable");
                RequireClose(invoiceSheet.Range("I12:I16").Cells().Sum(ReadDecimal), invoice.ExpectedPrintableSubtotalUsd.Value, "discounted five-line template subtotal");

                var expectedMxn = Math.Round(invoice.ExpectedTotalUsd.Value * invoice.ExchangeRate, 2, MidpointRounding.AwayFromZero);
                RequireClose(ReadDecimal(invoiceSheet.Cell("J20")), expectedMxn, "MXN total with fractional rate");
                Require(invoiceSheet.Cell("J20").Style.NumberFormat.Format.Contains("MXN"), "converted total is not labeled MXN");
                RequireFormula(invoiceSheet.Cell("J12"), "ROUND(I12*$I$10,2)", "MXN item conversion rounding");
                RequireFormula(invoiceSheet.Cell("J20"), "ROUND(I20*$I$10,2)", "MXN total conversion rounding");
                RequireClose(ReadDecimal(invoiceSheet.Cell("J13")), 689.37m, "MXN half-cent rounding");
                RequireClose(invoice.Items[1].AmountPeso, 689.37m, "model MXN half-cent rounding");

                RequireClose(ReadDecimal(invoiceSheet.Cell("I18")), 0m, "unselected top IVA amount");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I19")), 0m, "unselected top card-fee amount");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I41")), 0m, "unselected bottom IVA amount");
                RequireClose(ReadDecimal(invoiceSheet.Cell("I42")), 0m, "unselected bottom card-fee amount");

                var detailSheet = workbook.Worksheets.Single(sheet => sheet.Name.StartsWith("StaySync Detail", StringComparison.Ordinal));
                RequireClose(ReadDecimal(detailSheet.Cell("K2")), 180m, "detail direct discounted amount");
                RequireClose(ReadDecimal(detailSheet.Cell("K6")), 7.50m, "detail overflow discount amount one");
                RequireClose(ReadDecimal(detailSheet.Cell("K7")), 9m, "detail overflow discount amount two");
                RequireClose(detailSheet.Range("K2:K7").Cells().Sum(ReadDecimal), invoice.ExpectedPrintableSubtotalUsd.Value, "detail discounted subtotal");
            }
        }

        private static void VerifyDraftExchangeRateGuard()
        {
            var guard = new DraftExchangeRateGuard();
            var appliedKrwRate = 0m;
            Require(guard.TryApplyFetchedKrwRate(1499.50m, false, value => appliedKrwRate = value), "initial background lookup was not applied");
            guard.LockStoredKrwRate(1400.125m, value => appliedKrwRate = value);
            RequireClose(appliedKrwRate, 1400.125m, "stored draft rate after earlier background lookup");

            var backgroundApplied = guard.TryApplyFetchedKrwRate(1501.75m, false, value => appliedKrwRate = value);
            Require(!backgroundApplied, "background lookup replaced a stored draft rate");
            RequireClose(appliedKrwRate, 1400.125m, "stored draft rate after background lookup");

            var explicitApplied = guard.TryApplyFetchedKrwRate(1501.75m, true, value => appliedKrwRate = value);
            Require(explicitApplied, "explicit reissue refresh was blocked");
            RequireClose(appliedKrwRate, 1501.75m, "explicitly refreshed draft rate");

            var missingRateGuard = new DraftExchangeRateGuard();
            var missingRate = 0m;
            Require(missingRateGuard.TryApplyFetchedKrwRate(1501.75m, false, value => missingRate = value), "missing-rate setup lookup was not applied");
            missingRateGuard.LockStoredKrwRate(0m, value => missingRate = value);
            RequireClose(missingRate, 0m, "missing stored draft rate after earlier background lookup");
            var missingRateBackfilled = missingRateGuard.TryApplyFetchedKrwRate(1501.75m, false, value => missingRate = value);
            Require(!missingRateBackfilled, "background lookup backfilled a missing draft rate");
            RequireClose(missingRate, 0m, "missing stored draft rate");
        }

        private static void VerifyDraftDeletionGuard(string outputDirectory)
        {
            Directory.CreateDirectory(DraftFileGuard.OwnedDraftDirectory);
            var ownedPath = Path.Combine(
                DraftFileGuard.OwnedDraftDirectory,
                $"staysync-invoice-{DateTime.UtcNow.Ticks}.json");
            File.WriteAllText(ownedPath, "{}");
            Require(DraftFileGuard.TryDeleteOwnedDraft(ownedPath), "owned draft was not deleted");
            Require(!File.Exists(ownedPath), "owned draft remains after deletion");

            var externalPath = Path.Combine(outputDirectory, $"staysync-invoice-{DateTime.UtcNow.Ticks}.json");
            File.WriteAllText(externalPath, "{}");
            Require(!DraftFileGuard.TryDeleteOwnedDraft(externalPath), "external draft was deleted");
            Require(File.Exists(externalPath), "external draft is missing");
            File.Delete(externalPath);

            var unexpectedNamePath = Path.Combine(DraftFileGuard.OwnedDraftDirectory, "untrusted.json");
            File.WriteAllText(unexpectedNamePath, "{}");
            Require(!DraftFileGuard.TryDeleteOwnedDraft(unexpectedNamePath), "unexpected draft filename was deleted");
            Require(File.Exists(unexpectedNamePath), "unexpected draft filename is missing");
            File.Delete(unexpectedNamePath);
        }

        private static void VerifyExistingTemplateFeeCells(
            string outputDirectory,
            Invoice selectedFeeInvoice,
            Invoice unselectedFeeInvoice)
        {
            var templatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "FacturaTemplate.xlsx");
            Require(File.Exists(templatePath), "packaged FacturaTemplate.xlsx was not found");
            var selectedPath = Path.Combine(outputDirectory, "existing-template-selected-fees.xlsx");
            var unselectedPath = Path.Combine(outputDirectory, "existing-template-unselected-fees.xlsx");

            new ExcelExportService(templatePath).Export(selectedFeeInvoice, selectedPath);
            new ExcelExportService(templatePath).Export(unselectedFeeInvoice, unselectedPath);

            using (var workbook = new XLWorkbook(selectedPath))
            {
                var sheet = workbook.Worksheet(1);
                Require(sheet.Cell("F18").GetString() == "IVA(16%)", "existing top IVA label changed");
                Require(sheet.Cell("F19").GetString() == "수수료(3.5%)", "existing top card-fee label changed");
                Require(sheet.Cell("F41").GetString() == "IVA(16%)", "existing bottom IVA label changed");
                Require(sheet.Cell("F42").GetString() == "수수료(3.5%)", "existing bottom card-fee label changed");
                Require(sheet.Cell("F20").GetString() == "TOTAL", "existing top total label changed");
                Require(sheet.Cell("F43").GetString() == "TOTAL USD", "existing bottom total label changed");
                Require(IsMerged(sheet, "I21:J21"), "existing top conversion cells were unmerged");
                Require(IsMerged(sheet, "I44:J44"), "existing bottom conversion cells were unmerged");
                RequireClose(ReadDecimal(sheet.Cell("I18")), selectedFeeInvoice.FeeBreakdown.Vat.Amount, "existing selected top IVA");
                RequireClose(ReadDecimal(sheet.Cell("I19")), selectedFeeInvoice.FeeBreakdown.CardFee.Amount, "existing selected top card fee");
                RequireClose(ReadDecimal(sheet.Cell("I41")), selectedFeeInvoice.FeeBreakdown.Vat.Amount, "existing selected bottom IVA");
                RequireClose(ReadDecimal(sheet.Cell("I42")), selectedFeeInvoice.FeeBreakdown.CardFee.Amount, "existing selected bottom card fee");
                var detailSheet = workbook.Worksheets.Single(candidate => candidate.Name.StartsWith("StaySync Detail", StringComparison.Ordinal));
                Require(detailSheet.Cell("F8").GetString() == "원화 환전 수수료 3%", "existing exchange-fee detail path changed");
            }

            using (var workbook = new XLWorkbook(unselectedPath))
            {
                var sheet = workbook.Worksheet(1);
                RequireClose(ReadDecimal(sheet.Cell("I18")), 0m, "existing unselected top IVA");
                RequireClose(ReadDecimal(sheet.Cell("I19")), 0m, "existing unselected top card fee");
                RequireClose(ReadDecimal(sheet.Cell("I41")), 0m, "existing unselected bottom IVA");
                RequireClose(ReadDecimal(sheet.Cell("I42")), 0m, "existing unselected bottom card fee");
            }
        }

        private static void VerifyKoreanSaveErrorMessages()
        {
            var cases = new Exception[]
            {
                new UnauthorizedAccessException("Access is denied."),
                new PathTooLongException("The path is too long."),
                new DirectoryNotFoundException("Could not find a part of the path."),
                new IOException("The process cannot access the file.", unchecked((int)0x80070020)),
                new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)),
                new InvalidOperationException("Workbook save failed.")
            };
            foreach (var error in cases)
            {
                var message = ExcelExportErrorMessage.For(error);
                Require(message.Any(character => character >= '\uAC00' && character <= '\uD7A3'), "save error message is not Korean");
                Require(!message.Contains(error.Message), "raw English save error leaked to the user");
            }

            const string approvedValidation = "Invoice 수수료 스냅샷이 올바르지 않습니다.";
            Require(
                ExcelExportErrorMessage.For(new InvalidOperationException(approvedValidation)) == approvedValidation,
                "approved Korean validation message was replaced");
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

        private static void RequireFormula(IXLCell cell, string expected, string label)
        {
            var actual = cell.FormulaA1.Replace("=", string.Empty);
            Require(string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase), $"{label}: {actual}");
        }

        private static void RequireFormulaContains(IXLCell cell, string expected, string label)
        {
            var actual = cell.FormulaA1.Replace("=", string.Empty);
            Require(actual.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0, $"{label}: {actual}");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static void RequireClose(decimal actual, decimal expected, string label)
        {
            if (Math.Abs(actual - expected) > 0.005m)
            {
                throw new InvalidOperationException(
                    $"{label}: expected {expected.ToString(CultureInfo.InvariantCulture)}, actual {actual.ToString(CultureInfo.InvariantCulture)}");
            }
        }
    }
}
