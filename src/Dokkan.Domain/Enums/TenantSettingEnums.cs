namespace Dokkan.Domain.Enums;

/// <summary>What happens when a sale needs more stock than is on hand (Inventory add-on).</summary>
public enum InsufficientStockMode : byte
{
    Block = 1,
    Warn = 2,
}

/// <summary>How unearned installment price difference is rebated on early settlement.</summary>
public enum RebateMethod : byte
{
    Proportional = 1,
    RuleOf78 = 2,
    None = 3,
}
