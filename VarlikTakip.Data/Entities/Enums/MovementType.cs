namespace VarlikTakip.Data.Entities.Enums;

/// <summary>
/// Hareketin türü; raporda nereye sayılacağını belirler.
/// </summary>
public enum MovementType
{
    Opening = 0,

    Income = 1,

    Expense = 2,

    Transfer = 3,

    Revaluation = 4
}
