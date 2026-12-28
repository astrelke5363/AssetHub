using AssetHub.Contracts.Assets;
using AssetHub.Contracts.Common;
using AssetHub.Domain.Entities;

namespace AssetHub.Application.Abstractions;

public interface IAssignmentRepository
{
    Task<PagedResult<AssignmentDto>> SearchAsync(AssignmentQuery query, CancellationToken cancellationToken = default);

    Task<int> InsertAsync(AssetAssignment assignment, CancellationToken cancellationToken = default);
}
