using SinalMap.Domain;

namespace SinalMap.Application;

public interface INearbyWifiReader
{
    Task<NearbyWifiSnapshot> ReadAsync(Guid interfaceId, CancellationToken cancellationToken);
}
