using BackendAssessment.Dtos;

namespace BackendAssessment.Services;

public interface IExternalPostService
{
    Task<IReadOnlyList<ExternalPostResponse>> GetPostsAsync(CancellationToken cancellationToken);
}
