using MediatR;
using MusicCatalogContext.Domain.Enums;

namespace MusicCatalogContext.Features.MusicRelease.QcDecisions;

// QC's final decision on one revision of a release, received as a return event (#20, ADR 0004).
public record ApplyQcDecisionCommand(Guid EventId, Guid ReleaseId, int Revision, QcDecision Decision)
    : IRequest<ApplyQcDecisionResult>;

public enum ApplyQcDecisionResult
{
    // The release now has the decision's status.
    Applied,

    // Duplicate or a decision on an older revision: nothing changed. Still ack.
    Ignored,

    // The release no longer exists (e.g. deleted while in QC). Still ack.
    ReleaseNotFound
}
