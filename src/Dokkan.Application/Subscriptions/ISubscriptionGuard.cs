namespace Dokkan.Application.Subscriptions;

/// <summary>
/// Enforces the subscription rules. Collections and viewing are never blocked:
/// at the tier limit only adding customers is blocked; after trial/expiry only new sales are blocked.
/// </summary>
public interface ISubscriptionGuard
{
    /// <summary>Throws BusinessRuleException "CustomerLimitReached" when active customers are at the tier limit.</summary>
    Task EnsureCanAddCustomerAsync(CancellationToken ct = default);

    /// <summary>Throws BusinessRuleException "SubscriptionExpired" when the trial/period ended without payment.</summary>
    Task EnsureCanSellAsync(CancellationToken ct = default);
}
