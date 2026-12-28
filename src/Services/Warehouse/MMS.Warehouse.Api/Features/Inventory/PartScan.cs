namespace MMS.Warehouse.Features.Inventory;

/// <summary>
/// Luật chung cho luồng quét mã part của màn barcode: Picking và Receiving
/// phải ăn cùng một số lượng mỗi lần quét, nếu không người trong kho sẽ đếm
/// kiểu này ở cổng nhận và kiểu khác ở kệ hàng.
/// </summary>
public static class PartScan
{
    /// <summary>
    /// Một lần quét mã part ăn bao nhiêu.
    ///
    /// Vật tư chia kiện: trọn một size, vì mã part dán trên thùng nguyên. Vật
    /// tư đếm lẻ: một đơn vị. Size bằng 0 là dữ liệu master còn thiếu, không
    /// phải "quét không ăn gì" — rơi về 1 để người ở kho vẫn làm việc được.
    /// </summary>
    public static decimal StepFor(bool packingRequired, decimal masterMaterialSize) =>
        packingRequired && masterMaterialSize > 0 ? masterMaterialSize : 1m;
}
