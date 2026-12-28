using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MMS.Warehouse.Features.Picking;

/// <summary>
/// Kênh đẩy cho màn hình lấy hàng. Client vào nhóm theo phiếu đang mở và nhận
/// sự kiện <c>boardChanged</c> khi có ai đó nhận, quét, thả hay chốt phiếu đó.
///
/// Hub không gửi dữ liệu bảng: client nhận tín hiệu rồi gọi GET /api/picking/{id}
/// như bình thường, nên quyền xem và cache vẫn một đường. Xác thực bằng cùng
/// JWT của API, truyền qua query string vì WebSocket không mang header.
/// </summary>
[Authorize]
public sealed class PickingHub : Hub
{
    public const string Path = "/hubs/picking";

    public static string Group(int issueRequestId) => $"picking:{issueRequestId}";

    public Task Watch(int issueRequestId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, Group(issueRequestId));

    public Task Unwatch(int issueRequestId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(issueRequestId));
}

/// <summary>Phát sự kiện qua SignalR cho nhóm của phiếu vừa đổi.</summary>
public sealed class SignalRPickingNotifier : IPickingNotifier
{
    private readonly IHubContext<PickingHub> _hub;

    public SignalRPickingNotifier(IHubContext<PickingHub> hub)
    {
        _hub = hub;
    }

    public Task BoardChangedAsync(int issueRequestId, string requestNumber, CancellationToken ct = default) =>
        _hub.Clients.Group(PickingHub.Group(issueRequestId))
            .SendAsync("boardChanged", new { issueRequestId, requestNumber }, ct);
}
