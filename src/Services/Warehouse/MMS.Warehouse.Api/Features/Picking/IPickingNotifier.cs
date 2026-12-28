namespace MMS.Warehouse.Features.Picking;

/// <summary>
/// Báo cho các màn hình đang mở một bảng picking rằng nó vừa đổi.
///
/// Mỗi thao tác quét trả về nguyên bảng cho chính tablet gửi thao tác, nhưng
/// tablet thứ hai, màn PC của GPS, hay máy quét cầm tay đang nhìn cùng một
/// phiếu thì không biết gì nếu không được báo. Chỉ báo "đã đổi" kèm mã phiếu;
/// bên nhận tự gọi lại API để lấy bảng, nên không có dữ liệu nghiệp vụ nào đi
/// qua kênh đẩy và quyền xem vẫn do API kiểm.
/// </summary>
public interface IPickingNotifier
{
    Task BoardChangedAsync(int issueRequestId, string requestNumber, CancellationToken ct = default);
}

/// <summary>Mặc định khi không có kênh đẩy (test, công cụ dòng lệnh): không làm gì.</summary>
public sealed class NullPickingNotifier : IPickingNotifier
{
    public Task BoardChangedAsync(int issueRequestId, string requestNumber, CancellationToken ct = default) =>
        Task.CompletedTask;
}
