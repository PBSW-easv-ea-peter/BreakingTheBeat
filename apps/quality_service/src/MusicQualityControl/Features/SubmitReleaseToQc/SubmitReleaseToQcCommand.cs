using MediatR;

namespace MusicQualityControl.Features.SubmitReleaseToQc
{
    public record SubmitReleaseToQcCommand(Guid ReleaseId, int Revision, string Title, string? Version, string? EAN) : IRequest;
}
