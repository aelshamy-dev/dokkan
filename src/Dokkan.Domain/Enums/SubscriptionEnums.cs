namespace Dokkan.Domain.Enums;

public enum BillingCycle : byte
{
    Monthly = 1,
    Annual = 2,
}

public enum SubscriptionStatus : byte
{
    Trial = 1,
    PendingActivation = 2,
    Active = 3,
    Expired = 4,
}

public enum SubscriptionLineType : byte
{
    Tier = 1,
    AddOn = 2,
}
