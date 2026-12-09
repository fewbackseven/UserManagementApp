using UserManagementApp.Models;

namespace UserManagementApp.Services;

public interface ILocationService
{
    Task<IReadOnlyList<SharedLocation>> GetLocationsAsync(
        LocationBounds bounds,
        CancellationToken cancellationToken = default);

    Task<SharedLocation> CreateLocationAsync(
        LocationUpsertRequest location,
        CancellationToken cancellationToken = default);

    Task<SharedLocation> UpdateLocationAsync(
        string id,
        LocationUpsertRequest location,
        CancellationToken cancellationToken = default);

    Task ArchiveLocationAsync(
        string id,
        CancellationToken cancellationToken = default);
}
