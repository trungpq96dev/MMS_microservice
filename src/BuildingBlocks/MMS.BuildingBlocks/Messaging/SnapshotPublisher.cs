using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MMS.BuildingBlocks;

public sealed class SnapshotPublisher(
    IUnitOfWork uow,
    IEnumerable<ISnapshotSource> sources,
    IOptions<MessagingOptions> options,
    ILogger<SnapshotPublisher> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        foreach (var source in sources)
        {
            await uow.ExecuteInTransactionAsync(async innerCt =>
            {
                var first = await uow.ExecuteAsync(
                    """
                    INSERT INTO dbo.PublishedSnapshots (Name)
                    SELECT @Name
                    WHERE NOT EXISTS (SELECT 1 FROM dbo.PublishedSnapshots WITH (UPDLOCK, HOLDLOCK) WHERE Name = @Name);
                    """, new { source.Name }, innerCt);

                if (first == 1 || options.Value.RepublishSnapshots)
                {
                    await source.PublishAsync(innerCt);
                    logger.LogInformation("Đã xếp snapshot {Name} vào Outbox.", source.Name);
                }

                return 0;
            }, cancellationToken: ct);
        }
    }
}
