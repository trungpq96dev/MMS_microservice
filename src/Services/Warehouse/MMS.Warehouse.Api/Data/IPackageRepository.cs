namespace MMS.Warehousing;

public interface IPackageRepository
{
    /// <summary>Giữ khóa ghi các kiện tới hết transaction, theo thứ tự Id.</summary>
    Task LockAsync(IEnumerable<int> packageIds, CancellationToken ct = default);

    Task<PagedResult<Package>> SearchAsync(
        PagedQuery query, int? materialId, int? warehouseId, string? status, CancellationToken ct = default);

    Task<Package?> GetByIdAsync(int id, CancellationToken ct = default);

    /// <summary>Tra kiện theo nội dung mã QR (spec 6.1: QR chỉ chứa mã tham chiếu).</summary>
    Task<Package?> GetByNumberAsync(string packageNumber, CancellationToken ct = default);

    /// <summary>Đọc kèm khóa ghi, dùng khi quét để hai tablet không cùng lấy một kiện.</summary>
    Task<Package?> GetByNumberForUpdateAsync(string packageNumber, CancellationToken ct = default);

    /// <summary>
    /// Đổi trạng thái kèm điều kiện trạng thái cũ. Trả 0 khi ai đó đã đổi trước
    /// — người gọi trả 409 thay vì ghi đè.
    /// <para>
    /// <paramref name="expectedQuantity"/> là số lượng kiện phải còn nguyên.
    /// Trạng thái không đổi khi kiện bị TÁCH (chuyển kho lấy một phần), nên chỉ
    /// so trạng thái là chưa đủ: kiện quét 10 có thể tụt xuống 5 rồi vẫn xuất
    /// trót lọt. Truyền số lượng đã quét vào đây thì lần xuất ấy trả 0.
    /// </para>
    /// </summary>
    Task<int> ChangeStatusAsync(
        int packageId, string fromStatus, string toStatus, DateTime? issuedAt,
        decimal? expectedQuantity = null, CancellationToken ct = default);

    /// <summary>
    /// Trừ bớt số lượng trong một kiện đã bị mở, kèm điều kiện số lượng hiện
    /// tại để hai phiên cùng bóc một kiện không ghi đè lên nhau. Trả 0 khi điều
    /// kiện không còn đúng.
    /// </summary>
    Task<int> ReduceQuantityAsync(
        int packageId, decimal expectedQuantity, decimal amount, DateTime now, CancellationToken ct = default);

    /// <summary>
    /// Hạ số lượng của một kiện đang chờ về (Status = Expected) xuống đúng phần
    /// thực nhận, kèm điều kiện số lượng hiện tại. Dùng khi tablet gõ tay số
    /// nhận và thùng cuối chỉ về một phần. Trả 0 khi điều kiện không còn đúng.
    /// </summary>
    Task<int> SetExpectedQuantityAsync(
        int packageId, decimal expectedQuantity, decimal newQuantity, DateTime now,
        CancellationToken ct = default);

    /// <summary>Kiện còn lấy được của một lô, để gợi ý cho người đứng ở kho.</summary>
    Task<IReadOnlyList<Package>> GetAvailableByLotAsync(int lotId, CancellationToken ct = default);

    /// <summary>
    /// Kiện còn lấy được của một vật tư tại một kho, xếp theo FIFO của lô.
    /// Dùng khi chuyển kho: chuyến xe chở kiện nguyên, nên số lượng chuyển
    /// được quyết định bởi kiện chứ không bởi con số tồn.
    /// </summary>
    Task<IReadOnlyList<Package>> GetAvailableForTransferAsync(
        int materialId, int warehouseId, CancellationToken ct = default);
}
