using System;

namespace InvoiceMaker.Models
{
    public static class InvoiceRounding
    {
        public static decimal Usd(decimal value) =>
            Math.Round(value, 2, MidpointRounding.AwayFromZero);

        public static decimal Mxn(decimal value) =>
            Math.Round(value, 2, MidpointRounding.AwayFromZero);

        public static decimal Krw(decimal value) =>
            Math.Round(value, 0, MidpointRounding.AwayFromZero);
    }
}
