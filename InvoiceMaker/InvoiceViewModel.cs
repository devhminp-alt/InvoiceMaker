using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using InvoiceMaker.Models;
using InvoiceMaker.Services;
using DocumentFormat.OpenXml.Drawing.Diagrams;
using InvoiceMaker.Repositories;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace InvoiceMaker.ViewModels
{
    public class InvoiceViewModel : BaseViewModel
    {
        private readonly ExchangeRateService _exchangeRateService;
        private readonly DraftExchangeRateGuard _draftExchangeRateGuard;

        private bool _isLoadingRate;
        private decimal _exchangeRateUsdToKrw;
        private decimal _globalDiscountPercent;
        private DateTime? _lodgingStartDate;
        private DateTime? _lodgingEndDate;
        private readonly ItemMasterRepository _itemMasterRepo;
        private Dictionary<string, ItemMaster> _itemMasterMap;
        private string _exportResultPath;

        public InvoiceViewModel()
        {
            _exchangeRateService = new ExchangeRateService();
            _draftExchangeRateGuard = new DraftExchangeRateGuard();
            _itemMasterRepo = new ItemMasterRepository();

            // ItemName → ItemMaster 매핑
            _itemMasterRepo = new ItemMasterRepository();
            _itemMasterMap = _itemMasterRepo
                .GetAll()
                .ToDictionary(x => x.Description);

            Invoice = new Invoice();
            Items = Invoice.Items;

            // 기본 날짜
            LodgingStartDate = DateTime.Today;
            LodgingEndDate = DateTime.Today.AddDays(1);
            // 항목 타입 리스트
            ItemTypes = new ObservableCollection<string>(_itemMasterMap.Keys);
            /*
            ItemTypes = new ObservableCollection<string>
            {
                "숙박",
                "출퇴근",
                "공항픽업",
                "오마카세",
                "주말식사",
                "렌터카"
            };
            */
            // 커맨드
            RefreshRateCommand = new RelayCommand(async _ => await LoadExchangeRateAsync(explicitRefresh: true));
            ExportToExcelCommand = new RelayCommand(_ => ExportToExcel());
            AddItemCommand = new RelayCommand(_ => AddNewItem());
            RemoveItemCommand = new RelayCommand(p => RemoveItem(p as InvoiceItem));
            MoveItemUpCommand = new RelayCommand(p => MoveUp(p as InvoiceItem));
            MoveItemDownCommand = new RelayCommand(p => MoveDown(p as InvoiceItem));
            var repo = new ReservationRepository();
         /*
            Reservations = new ObservableCollection<Reservation>(
                repo.GetInvoiceableReservations()
            );*/

            // 초기에 기본 항목 1개 (숙박)
            AddInitialItem("숙박");

            // 컬렉션 변경 이벤트
            Items.CollectionChanged += Items_CollectionChanged;

            // 시작 시 환율 로딩
            Task.Run(async () => await LoadExchangeRateAsync());
        }

        // ===== 프로퍼티 =====

        public Invoice Invoice
        {
            get;
        }

        public ObservableCollection<InvoiceItem> Items
        {
            get;
        }

        public ObservableCollection<string> ItemTypes
        {
            get;
        }

        public ObservableCollection<Reservation> Reservations
        {
            get;
        }
        public Reservation SelectedReservation
        {
            get; set;
        }


        public bool IsLoadingRate
        {
            get => _isLoadingRate;
            set
            {
                if (_isLoadingRate != value)
                {
                    _isLoadingRate = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>1 USD = ? MXN</summary>
        public decimal ExchangeRateUsdToMxn
        {
            get => Invoice.ExchangeRate;
            set
            {
                if (Invoice.ExchangeRate != value)
                {
                    Invoice.ExchangeRate = value;
                    OnPropertyChanged();
                    UpdateItemExchangeRates();
                }
            }
        }

        /// <summary>1 USD = ? KRW</summary>
        public decimal ExchangeRateUsdToKrw
        {
            get => Invoice.ExchangeRateKrw;
            set
            {
                if (Invoice.ExchangeRateKrw != value)
                {
                    Invoice.ExchangeRateKrw = value;
                    OnPropertyChanged();
                    UpdateItemExchangeRates();
                }
            }
        }
        
        /// <summary>전체 할인율 (%)</summary>
        public decimal GlobalDiscountPercent
        {
            get => _globalDiscountPercent;
            set
            {
                if (_globalDiscountPercent != value)
                {
                    _globalDiscountPercent = value;
                    OnPropertyChanged();

                    foreach (var item in Items)
                    {
                        item.DiscountPercent = value;
                    }

                    RecalculateTotals();
                }
            }
        }

        public DateTime? LodgingStartDate
        {
            get => _lodgingStartDate;
            set
            {
                if (_lodgingStartDate != value)
                {
                    _lodgingStartDate = value;
                    OnPropertyChanged();
                    ApplyHeaderDatesToItems();
                }
            }
        }

        public DateTime? LodgingEndDate
        {
            get => _lodgingEndDate;
            set
            {
                if (_lodgingEndDate != value)
                {
                    _lodgingEndDate = value;
                    OnPropertyChanged();
                    ApplyHeaderDatesToItems();
                }
            }
        }

        public decimal TotalUsd => Invoice.TotalUsd;
        public decimal TotalPeso => Invoice.TotalPeso;
        public decimal TotalKrw => Invoice.TotalKrw;

        // ===== Commands =====

        public ICommand RefreshRateCommand
        {
            get;
        }
        public ICommand ExportToExcelCommand
        {
            get;
        }
        public ICommand AddItemCommand
        {
            get;
        }
        public ICommand RemoveItemCommand
        {
            get;
        }

        // ===== 로직 =====

        private async Task LoadExchangeRateAsync(bool explicitRefresh = false)
        {
            try
            {
                IsLoadingRate = true;

                // USD -> MXN
                var mxn = await _exchangeRateService.GetRateAsync("MXN");
                if (mxn.HasValue)
                {
                    ExchangeRateUsdToMxn = mxn.Value;
                }

                // USD -> KRW
                var krw = await _exchangeRateService.GetRateAsync("KRW");
                _draftExchangeRateGuard.TryApplyFetchedKrwRate(
                    krw,
                    explicitRefresh,
                    rate => ExchangeRateUsdToKrw = rate);

                RecalculateTotals();
            }
            finally
            {
                IsLoadingRate = false;
            }
        }

        private void UpdateItemExchangeRates()
        {
            foreach (var item in Items)
            {
                item.ExchangeRate = ExchangeRateUsdToMxn;
                item.ExchangeRateKrw = ExchangeRateUsdToKrw;
            }

            RecalculateTotals();
        }

        private void Items_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (InvoiceItem item in e.NewItems)
                {
                    SubscribeItem(item);
                }
            }

            if (e.OldItems != null)
            {
                foreach (InvoiceItem item in e.OldItems)
                {
                    item.PropertyChanged -= InvoiceItem_PropertyChanged;
                }
            }

            RecalculateTotals();
        }

        private void SubscribeItem(InvoiceItem item)
        {
            item.PropertyChanged += InvoiceItem_PropertyChanged;
            item.ExchangeRate = ExchangeRateUsdToMxn;
            item.ExchangeRateKrw = ExchangeRateUsdToKrw;
            item.DiscountPercent = GlobalDiscountPercent;
        }

        private void InvoiceItem_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            var item = sender as InvoiceItem;
            if (item == null) return;

            if (e.PropertyName == nameof(InvoiceItem.ItemType))
            {
                item.UnitPrice = GetDefaultUnitPrice(item.ItemType);

                DateTime start = LodgingStartDate ?? DateTime.Today;
                DateTime end = LodgingEndDate ?? start.AddDays(1);

                item.StartDate = start;
                switch(item.ItemType)
                {
                    case "공항픽업":
                    case "오마카세":
                        item.EndDate = start;
                        break;
                    case "렌터카":
                        item.EndDate = end.AddDays(-1);
                        break;
                    default:
                        item.EndDate = end;
                        break;
                }

                item.DiscountPercent = GlobalDiscountPercent;
            }

            if (e.PropertyName == nameof(InvoiceItem.StartDate) ||
                e.PropertyName == nameof(InvoiceItem.EndDate) ||
                e.PropertyName == nameof(InvoiceItem.Quantity) ||
                e.PropertyName == nameof(InvoiceItem.UnitPrice) ||
                e.PropertyName == nameof(InvoiceItem.UnitPrice) ||
                e.PropertyName == nameof(InvoiceItem.ExchangeRate) ||
                e.PropertyName == nameof(InvoiceItem.ExchangeRateKrw) ||
                e.PropertyName == nameof(InvoiceItem.DiscountPercent) ||
                e.PropertyName == nameof(InvoiceItem.Days))
            {
                RecalculateTotals();
            }
        }

        public void RecalculateTotals()
        {
            OnPropertyChanged(nameof(TotalUsd));
            OnPropertyChanged(nameof(TotalPeso));
            OnPropertyChanged(nameof(TotalKrw));
        }

        public void LoadDraft(string path)
        {
            var draft = JsonSerializer.Deserialize<InvoiceDraft>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (draft == null) return;
            Invoice.ClientName = draft.ClientName ?? string.Empty;
            Invoice.InvoiceNo = draft.InvoiceNo ?? string.Empty;
            Invoice.InvoiceKind = draft.InvoiceKind ?? string.Empty;
            Invoice.ExpectedTotalUsd = draft.ExpectedTotalUsd;
            Invoice.ExpectedSubtotalUsd = draft.ExpectedSubtotalUsd;
            Invoice.ExpectedPrintableSubtotalUsd = draft.ExpectedPrintableSubtotalUsd;
            Invoice.FeeBreakdown = draft.FeeBreakdown;
            _draftExchangeRateGuard.LockStoredKrwRate(
                draft.ExchangeRateUsdToKrw,
                rate => ExchangeRateUsdToKrw = rate);
            LodgingStartDate = draft.StartDate;
            LodgingEndDate = draft.EndDate;
            Items.Clear();
            foreach (var source in draft.Items ?? new List<InvoiceDraftItem>())
            {
                var item = new InvoiceItem { ItemType = source.ItemType ?? "숙박", Description = source.Description ?? string.Empty, RoomNumber = source.RoomNumber ?? string.Empty, Quantity = Math.Max(1, source.Quantity), UnitPrice = source.UnitPrice, StartDate = source.StartDate, EndDate = source.EndDate };
                Items.Add(item);
                // Collection subscription applies the current UI-wide discount.
                // Restore the immutable draft line value afterwards.
                item.DiscountPercent = source.DiscountPercent;
            }
            if (Items.Count == 0) AddInitialItem("숙박");
            OnPropertyChanged(nameof(Invoice));
            RecalculateTotals();
        }

        public void SetExportResultPath(string path)
        {
            _exportResultPath = path;
        }

        private class InvoiceDraft
        {
            public string InvoiceNo { get; set; }
            public string InvoiceKind { get; set; }
            public decimal? ExpectedSubtotalUsd { get; set; }
            public decimal? ExpectedPrintableSubtotalUsd { get; set; }
            public decimal? ExpectedTotalUsd { get; set; }
            public decimal ExchangeRateUsdToKrw { get; set; }
            public InvoiceFeeBreakdown FeeBreakdown { get; set; }
            public string ClientName { get; set; }
            public DateTime? StartDate { get; set; }
            public DateTime? EndDate { get; set; }
            public List<InvoiceDraftItem> Items { get; set; }
        }

        private class InvoiceDraftItem
        {
            public string ItemType { get; set; }
            public string Description { get; set; }
            public string RoomNumber { get; set; }
            public int Quantity { get; set; }
            public decimal UnitPrice { get; set; }
            public decimal DiscountPercent { get; set; }
            public DateTime? StartDate { get; set; }
            public DateTime? EndDate { get; set; }
        }

        private void ApplyHeaderDatesToItems()
        {
            if (!LodgingStartDate.HasValue || !LodgingEndDate.HasValue)
                return;

            DateTime start = LodgingStartDate.Value.Date;
            DateTime end = LodgingEndDate.Value.Date;
            if (end < start) end = start;

            foreach (var item in Items)
            {
                item.StartDate = start;
                item.EndDate = (item.ItemType == "공항픽업" || item.ItemType == "오마카세")
                    ? start
                    : end;
            }

            RecalculateTotals();
        }

        private void AddInitialItem(string itemType)
        {
            DateTime start = LodgingStartDate ?? DateTime.Today;
            DateTime end = LodgingEndDate ?? start.AddDays(1);

            var item = new InvoiceItem
            {
                ItemType = itemType,
                Description = string.Empty,
                Quantity = 1,
                UnitPrice = GetDefaultUnitPrice(itemType),
                ExchangeRate = ExchangeRateUsdToMxn,
                ExchangeRateKrw = ExchangeRateUsdToKrw,
                DiscountPercent = GlobalDiscountPercent
            };

            if (itemType == "공항픽업" || itemType == "오마카세")
            {
                item.StartDate = start;
                item.EndDate = start;
            }
            else
            {
                item.StartDate = start;
                item.EndDate = end;
            }

            Items.Add(item);
        }

        public ICommand MoveItemUpCommand { get; }
        public ICommand MoveItemDownCommand { get; }

        private void MoveUp(InvoiceItem item)
        {
            int index = Items.IndexOf(item);
            if (index > 0)
                Items.Move(index, index - 1);
        }

        private void MoveDown(InvoiceItem item)
        {
            int index = Items.IndexOf(item);
            if (index < Items.Count - 1)
                Items.Move(index, index + 1);
        }

        private void AddNewItem()
        {
            DateTime start = LodgingStartDate ?? DateTime.Today;
            DateTime end = LodgingEndDate ?? start.AddDays(1);

            var item = new InvoiceItem
            {
                ItemType = "숙박",
                Description = string.Empty,
                Quantity = 1,
                UnitPrice = GetDefaultUnitPrice("숙박"),
                ExchangeRate = ExchangeRateUsdToMxn,
                ExchangeRateKrw = ExchangeRateUsdToKrw,
                DiscountPercent = GlobalDiscountPercent
            };

            item.StartDate = start;
            item.EndDate = end;

            Items.Add(item);
        }

        private void RemoveItem(InvoiceItem item)
        {
            if (item == null) return;
            Items.Remove(item);
        }

        private decimal GetDefaultUnitPrice(string itemType)
        {
            if (_itemMasterMap != null &&
                _itemMasterMap.TryGetValue(itemType, out var master))
            {
                return master.UnitPrice;
            }

            // 안전장치 (DB에 없을 경우)
            return 0m;
        }

        private void ExportToExcel()
        {
            try
            {
                ValidateStaySyncChargeSnapshot();
                if (Invoice.ExpectedPrintableSubtotalUsd.HasValue && Math.Abs(Invoice.ItemSubtotalUsd - Invoice.ExpectedPrintableSubtotalUsd.Value) > 0.005m)
                {
                    MessageBox.Show($"StaySync Excel 상세 소계({Invoice.ExpectedPrintableSubtotalUsd.Value:0.00} USD)와 Excel 항목 합계({Invoice.ItemSubtotalUsd:0.00} USD)가 일치하지 않습니다. Invoice 출력을 다시 시작해 주세요.");
                    return;
                }
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                var templatePath = Path.Combine(baseDir, "Templates", "FacturaTemplate.xlsx");

                if (!File.Exists(templatePath))
                {
                    MessageBox.Show("엑셀 템플릿 파일을 찾을 수 없습니다.\n" + templatePath);
                    return;
                }

                var dialog = new SaveFileDialog
                {
                    Filter = "Excel 파일 (*.xlsx)|*.xlsx",
                    FileName = string.IsNullOrWhiteSpace(Invoice.InvoiceNo)
                        ? $"Factura_{Invoice.ClientName}_{Invoice.InvoiceDate.ToString("yyyyMMdd")}.xlsx"
                        : $"{Invoice.InvoiceNo}_{(Invoice.InvoiceKind == "FINAL_INVOICE" ? "Final" : "Reservation")}.xlsx"
                };
                
                if (dialog.ShowDialog() == true)
                {
                    var exporter = new ExcelExportService(templatePath);
                    exporter.Export(Invoice, dialog.FileName);

                    MessageBox.Show("엑셀 파일이 생성되었습니다.\n" + dialog.FileName);

                    // 자동으로 엑셀 열기
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialog.FileName)
                    {
                        UseShellExecute = true
                    });

                    // StaySync에는 엑셀 실행을 요청한 뒤 출력 완료를 알린다.
                    // 이 순서를 지켜야 첨부 확인창이 엑셀보다 먼저 표시되지 않는다.
                    if (!string.IsNullOrWhiteSpace(_exportResultPath))
                    {
                        File.WriteAllText(_exportResultPath, dialog.FileName);
                    }
                }
            }
            catch (Exception ex)
            {
                var errorMessage = ExcelExportErrorMessage.For(ex);
                if (!string.IsNullOrWhiteSpace(_exportResultPath))
                {
                    try { File.WriteAllText(_exportResultPath, "ERROR:" + errorMessage); }
                    catch { /* 화면의 한글 오류 안내를 우선하고 결과 통지 실패는 무시한다. */ }
                }
                MessageBox.Show(
                    errorMessage,
                    "Excel 저장 오류",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private static decimal RoundMoney(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static void RequireClose(decimal actual, decimal expected, string label)
        {
            if (Math.Abs(actual - expected) > 0.005m)
                throw new InvalidOperationException($"{label} 계산값이 StaySync 청구 스냅샷과 일치하지 않습니다.");
        }

        private void ValidateStaySyncChargeSnapshot()
        {
            if (!Invoice.ExpectedSubtotalUsd.HasValue && !Invoice.ExpectedTotalUsd.HasValue && Invoice.FeeBreakdown == null)
                return;
            if (!Invoice.ExpectedSubtotalUsd.HasValue || !Invoice.ExpectedPrintableSubtotalUsd.HasValue || !Invoice.ExpectedTotalUsd.HasValue || Invoice.FeeBreakdown == null)
                throw new InvalidOperationException("StaySync Invoice 수수료 스냅샷이 완전하지 않습니다. Invoice 출력을 다시 시작해 주세요.");

            var fees = Invoice.FeeBreakdown;
            var subtotal = RoundMoney(Invoice.ExpectedSubtotalUsd.Value);
            RequireClose(Invoice.ItemSubtotalUsd, Invoice.ExpectedPrintableSubtotalUsd.Value, "Excel 상세 소계");

            if (!string.Equals(fees.CalculationOrder, "DISCOUNTED_SUBTOTAL>VAT>CARD_FEE>KRW_EXCHANGE_FEE", StringComparison.Ordinal))
                throw new InvalidOperationException("StaySync Invoice 수수료 계산 순서가 승인된 정책과 일치하지 않습니다.");
            if (fees.PaymentMethod != "CASH" && fees.PaymentMethod != "CARD" && fees.PaymentMethod != "TRANSFER")
                throw new InvalidOperationException("StaySync Invoice 결제 수단이 올바르지 않습니다.");
            if (fees.PaymentCurrency != "USD" && fees.PaymentCurrency != "KRW")
                throw new InvalidOperationException("StaySync Invoice 결제 통화가 올바르지 않습니다.");
            if (fees.PaymentCurrency == "KRW" && Invoice.ExchangeRateKrw <= 0m)
                throw new InvalidOperationException("KRW Invoice에 사용할 USD→KRW 적용 환율이 없습니다.");

            RequireClose(fees.Vat.Rate, 0.16m, "부가세율");
            RequireClose(fees.CardFee.Rate, 0.035m, "카드 수수료율");
            RequireClose(fees.ExchangeFee.Rate, 0.03m, "원화 환전 수수료율");

            var vatBasis = subtotal;
            var vatAmount = fees.Vat.Applied ? RoundMoney(vatBasis * fees.Vat.Rate) : 0m;
            RequireClose(fees.Vat.BasisAmount, vatBasis, "부가세 기준액");
            RequireClose(fees.Vat.Amount, vatAmount, "부가세");

            var cardBasis = RoundMoney(subtotal + vatAmount);
            var cardAmount = fees.CardFee.Applied ? RoundMoney(cardBasis * fees.CardFee.Rate) : 0m;
            RequireClose(fees.CardFee.BasisAmount, cardBasis, "카드 수수료 기준액");
            RequireClose(fees.CardFee.Amount, cardAmount, "카드 수수료");

            var exchangeBasis = RoundMoney(cardBasis + cardAmount);
            var exchangeAmount = fees.ExchangeFee.Applied ? RoundMoney(exchangeBasis * fees.ExchangeFee.Rate) : 0m;
            RequireClose(fees.ExchangeFee.BasisAmount, exchangeBasis, "원화 환전 수수료 기준액");
            RequireClose(fees.ExchangeFee.Amount, exchangeAmount, "원화 환전 수수료");
            RequireClose(
                Invoice.ExpectedPrintableSubtotalUsd.Value,
                RoundMoney(subtotal + exchangeAmount),
                "Excel 상세 소계");

            var finalTotal = RoundMoney(exchangeBasis + exchangeAmount);
            RequireClose(Invoice.ExpectedTotalUsd.Value, finalTotal, "최종 청구액");
        }
    }
}
