namespace MMS.Warehouse.Features.Receiving;

public static class PackageSplitter
{
    /// <summary>Chia theo kích thước kiện; phần lẻ thành một kiện nhỏ hơn.</summary>
    public static IEnumerable<decimal> Split(decimal quantity, decimal packSize)
    {
        if (packSize <= 0)
        {
            yield return quantity;
            yield break;
        }

        for (; quantity >= packSize; quantity -= packSize)
        {
            yield return packSize;
        }

        if (quantity > 0)
        {
            yield return quantity;
        }
    }
}
