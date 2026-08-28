using System;

namespace InvoiceMaker.Services
{
    /// <summary>
    /// Prevents a background exchange-rate lookup from replacing the KRW rate
    /// stored with a StaySync invoice draft. A user-triggered refresh remains an
    /// explicit opt-in for reissuing the invoice with a different rate.
    /// </summary>
    public sealed class DraftExchangeRateGuard
    {
        private readonly object _sync = new object();
        private bool _storedKrwRateLocked;

        public void LockStoredKrwRate(decimal rate, Action<decimal> applyRate)
        {
            if (applyRate == null) throw new ArgumentNullException(nameof(applyRate));

            lock (_sync)
            {
                _storedKrwRateLocked = true;
                // Zero is meaningful: a draft without a stored KRW rate must
                // remain invalid instead of inheriting an earlier live lookup.
                applyRate(rate);
            }
        }

        public bool TryApplyFetchedKrwRate(
            decimal? rate,
            bool explicitRefresh,
            Action<decimal> applyRate)
        {
            if (!rate.HasValue) return false;
            if (applyRate == null) throw new ArgumentNullException(nameof(applyRate));

            lock (_sync)
            {
                if (_storedKrwRateLocked && !explicitRefresh)
                    return false;

                applyRate(rate.Value);
                return true;
            }
        }
    }
}
