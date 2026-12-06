namespace Dokkan.Domain.Enums;

public enum DownPaymentType : byte
{
    Fixed = 1,
    Percent = 2,
}

/// <summary>How interest is charged on the financed amount.</summary>
public enum InterestMethod : byte
{
    None = 1,

    /// <summary>Interest = financed x annual rate x years, spread equally.</summary>
    Flat = 2,

    /// <summary>Annuity on the declining balance: P x r / (1 - (1 + r)^-n), r = annual / 12.</summary>
    Reducing = 3,

    /// <summary>A fixed total interest in EGP, spread equally over the installments.</summary>
    FixedAmount = 4,
}

public enum AdminFeeType : byte
{
    None = 1,
    Fixed = 2,

    /// <summary>Percent of the financed amount.</summary>
    Percent = 3,
}

public enum AdminFeeTiming : byte
{
    /// <summary>Paid at signing together with the down payment.</summary>
    Upfront = 1,

    /// <summary>Divided over the installments.</summary>
    Spread = 2,
}

public enum SaleType : byte
{
    Cash = 1,
    Installment = 2,
}

public enum SaleStatus : byte
{
    /// <summary>Installment contract with money still due.</summary>
    Active = 1,

    /// <summary>Cash sale, or every installment paid on schedule.</summary>
    Completed = 2,

    /// <summary>Paid off early (early settlement).</summary>
    Settled = 3,

    Cancelled = 4,
}

public enum InstallmentStatus : byte
{
    Pending = 1,
    Partial = 2,
    Paid = 3,

    /// <summary>Closed by early settlement (possibly with a rebate).</summary>
    Settled = 4,
}

public enum PaymentType : byte
{
    DownPayment = 1,
    CashSale = 2,
    Installment = 3,
    EarlySettlement = 4,
}

public enum PaymentMethod : byte
{
    Cash = 1,
    Transfer = 2,
    Wallet = 3,
}
