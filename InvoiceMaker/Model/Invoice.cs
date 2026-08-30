using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace InvoiceMaker.Models
{
    public class Invoice
    {
        public Invoice()
        {
            InvoiceDate = DateTime.Today;
            ClientName = string.Empty;
            Items = new ObservableCollection<InvoiceItem>();
        }

        public DateTime InvoiceDate
        {
            get; set;
        }

        public string ClientName
        {
            get; set;
        }

        /// <summary>
        /// 1 USD = ? MXN (엑셀 템플릿용)
        /// </summary>
        public decimal ExchangeRate
        {
            get; set;
        }

        /// <summary>
        /// 1 USD = ? KRW (엑셀 템플릿용)
        /// </summary>
        public decimal ExchangeRateKrw
        {
            get; set;
        }

        public ObservableCollection<InvoiceItem> Items
        {
            get;
        }

        public decimal ItemSubtotalUsd => Items.Sum(i => i.AmountUsd);
        public decimal TotalUsd => ExpectedTotalUsd ?? ItemSubtotalUsd;
        public decimal TotalPeso => InvoiceRounding.Mxn(TotalUsd * ExchangeRate);
        public decimal TotalKrw => InvoiceRounding.Krw(TotalUsd * ExchangeRateKrw);

        public long InvoiceId
        {
            get; set;
        }
        public long ReservationId
        {
            get; set;
        }
        public string InvoiceNo
        {
            get; set;
        }
        public string InvoiceKind
        {
            get; set;
        }
        public decimal? ExpectedTotalUsd
        {
            get; set;
        }

        public decimal? ExpectedSubtotalUsd
        {
            get; set;
        }

        public decimal? ExpectedPrintableSubtotalUsd
        {
            get; set;
        }

        public InvoiceFeeBreakdown FeeBreakdown
        {
            get; set;
        }

    }

    public class InvoiceFeeBreakdown
    {
        public string CalculationOrder { get; set; }
        public string PaymentMethod { get; set; }
        public string PaymentCurrency { get; set; }
        public InvoiceFeeComponent Vat { get; set; } = new InvoiceFeeComponent();
        public InvoiceFeeComponent CardFee { get; set; } = new InvoiceFeeComponent();
        public InvoiceFeeComponent ExchangeFee { get; set; } = new InvoiceFeeComponent();
    }

    public class InvoiceFeeComponent
    {
        public bool Applied { get; set; }
        public decimal Rate { get; set; }
        public decimal BasisAmount { get; set; }
        public decimal Amount { get; set; }
    }
}
