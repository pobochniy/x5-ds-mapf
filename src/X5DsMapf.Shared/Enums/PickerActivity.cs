namespace X5DsMapf.Shared.Enums;

/// <summary>
/// Что делает пикер на тике смены (спец. simulation, 4). Копия на клиенте —
/// <c>shared/enums/picker-activity.enum.ts</c>, значения только в конец
/// </summary>
public enum PickerActivity
{
    /// <summary>Ждёт заказ или застрял в заторе</summary>
    Idle = 0,

    /// <summary>Идёт по маршруту</summary>
    Walking = 1,

    /// <summary>Выбирает SKU у стеллажа</summary>
    Picking = 2,

    /// <summary>Упаковывает заказ на станции</summary>
    Packing = 3
}