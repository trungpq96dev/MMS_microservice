namespace MMS.Notification.Features.Labels;

/// <summary>
/// Sinh ảnh QR từ một chuỗi mã.
///
/// Chỉ nhận chuỗi, không nhận đối tượng nghiệp vụ: spec 6.1 nói QR chỉ chứa mã
/// tham chiếu, backend tự tra phần còn lại. Giao diện hẹp như vậy để không ai
/// lỡ tay nhét giá vốn hay tên phòng ban vào mã QR dán ngoài thùng hàng.
/// </summary>
public interface IQrCodeGenerator
{
    /// <summary>Ảnh PNG của mã QR.</summary>
    /// <param name="payload">Chuỗi mã, ví dụ "IR-202612-0001" hoặc "LOT-2026-01-03".</param>
    /// <param name="pixelsPerModule">Độ lớn mỗi ô; càng lớn ảnh càng nét khi in.</param>
    byte[] CreatePng(string payload, int pixelsPerModule = 8);
}
