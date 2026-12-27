using MMS.Contracts;

namespace MMS.BuildingBlocks;

/// <summary>
/// Người đứng sau event đang xử lý. Ngoài HTTP request, ICurrentUser lấy danh
/// tính từ đây để sổ cái và audit ghi đúng người, không phải "hệ thống".
/// </summary>
public sealed class MessageActor
{
    public int? UserId { get; private set; }
    public string? UserName { get; private set; }

    public void Set(EventActor actor) => (UserId, UserName) = (actor.UserId, actor.UserName);
}
