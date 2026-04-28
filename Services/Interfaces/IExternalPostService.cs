using BackendAssessment.Dtos;

namespace BackendAssessment.Services.Interfaces;

public interface IExternalPostService
{
    Task<IReadOnlyList<ExternalPostResponse>> GetPostsAsync(CancellationToken cancellationToken);
}
