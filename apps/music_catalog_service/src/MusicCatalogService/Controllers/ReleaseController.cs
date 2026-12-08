using MusicCatalogService.Contracts.MusicRelease.Create;
using MusicCatalogService.Contracts.MusicRelease.Get;
using MusicCatalogService.Contracts.MusicRelease.Update;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MusicCatalogContext.Features.MusicRelease.Create;
using MusicCatalogContext.Features.MusicRelease.Delete;
using MusicCatalogContext.Features.MusicRelease.GetAll;
using MusicCatalogContext.Features.MusicRelease.GetById;
using MusicCatalogContext.Features.MusicRelease.Update;
using MusicCatalogContext.Features.MusicRelease.Withdraw;

namespace MusicCatalogService.Controllers
{

    [Route("api/[controller]")]
    [Authorize(AuthenticationSchemes = "Bearer")]
    [ApiController]
    public class ReleaseController : ControllerBase
    {
        private readonly IMediator _mediator;

        public ReleaseController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpPost]
        [Authorize(Roles = "Admin,Content creator")]
        public async Task<IActionResult> CreateRelease([FromBody] CreateReleaseRequest request, CancellationToken cancellationToken)
        {
            if (request is null)
                return BadRequest("Request body is required.");

            try
            {
                if (request.GenreId is null || request.GenreId == Guid.Empty)
                    return BadRequest("Genre is required.");

                if (request.LanguageId is null || request.LanguageId == Guid.Empty)
                    return BadRequest("Language is required.");

                var status = request.Status switch
                {
                    MusicCatalogService.Contracts.MusicRelease.Create.ReleaseStatusDto.Draft
                        => MusicCatalogContext.Domain.Enums.ReleaseStatus.Draft,

                    MusicCatalogService.Contracts.MusicRelease.Create.ReleaseStatusDto.ReadyForQc
                        => MusicCatalogContext.Domain.Enums.ReleaseStatus.ReadyForQc,

                    _ => throw new ArgumentOutOfRangeException(nameof(request.Status))
                };

                var command = new CreateReleaseCommand(
                    request.Title,
                    request.Version,
                    request.EAN,
                    status,
                    request.ReleaseDate,
                    request.GenreId.Value,
                    request.LanguageId.Value,
                    request.Volumes?.Select(v => new CreateReleaseVolumeInput(
                        v.VolumeNumber,
                        v.Tracks?.Select(t => new CreateReleaseTrackInput(
                            t.TrackNumber,
                            t.TrackId
                        )).ToList() ?? new()
                    )).ToList() ?? new(),
                    request.Contributions?.Select(c => new CreateReleaseContributionInput(
                        c.ContributorId,
                        c.RoleIds
                    )).ToList() ?? new()
                );

                var result = await _mediator.Send(command, cancellationToken);

                return Ok(result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Content creator,Quality controller")]
        public async Task<ActionResult<List<ReleaseResponse>>> GetAllReleases(CancellationToken cancellationToken)
        {
            var releases = await _mediator.Send(
                new GetAllReleasesQuery(),
                cancellationToken);

            var response = releases.Select(r => new ReleaseResponse
            {
                Id = r.Id,
                Title = r.Title,
                Version = r.Version,
                EAN = r.EAN,
                ReleaseDate = r.ReleaseDate,
                GenreName = r.GenreName,
                LanguageName = r.LanguageName,
                Status = r.Status,
            }).ToList();

            return Ok(response);
        }

        [HttpGet("{id:guid}")]
        [Authorize(Roles = "Admin,Content creator,Quality controller")]
        public async Task<ActionResult<ReleaseDetailsResponse>> GetReleaseById(Guid id, CancellationToken cancellationToken)
        {
            var release = await _mediator.Send(new GetReleaseByIdQuery(id), cancellationToken);

            if (release is null)
                return NotFound();

            return Ok(release);
        }

        [HttpPut("{id:guid}")]
        [Authorize(Roles = "Admin,Content creator")]
        public async Task<IActionResult> UpdateRelease(Guid id, [FromBody] UpdateReleaseRequest request, CancellationToken cancellationToken)
        {
            if (request is null)
                return BadRequest("Request body is required.");

            if (string.IsNullOrWhiteSpace(request.Title))
                return BadRequest("Title is required.");

            if (request.GenreId is null || request.GenreId == Guid.Empty)
                return BadRequest("Genre is required.");

            if (request.LanguageId is null || request.LanguageId == Guid.Empty)
                return BadRequest("Language is required.");

            if (request.Volumes is null || !request.Volumes.Any())
                return BadRequest("At least one volume is required.");

            if (request.Volumes.Any(v => v.Tracks is null || !v.Tracks.Any()))
                return BadRequest("Each volume must contain at least one track.");

            if (request.Volumes.SelectMany(v => v.Tracks).Any(t => t.TrackId == Guid.Empty))
                return BadRequest("All track rows must have a selected track.");

            var status = request.Status switch
            {
                MusicCatalogService.Contracts.MusicRelease.Update.ReleaseStatusDto.Draft
                    => MusicCatalogContext.Domain.Enums.ReleaseStatus.Draft,

                MusicCatalogService.Contracts.MusicRelease.Update.ReleaseStatusDto.ReadyForQc
                    => MusicCatalogContext.Domain.Enums.ReleaseStatus.ReadyForQc,

                _ => throw new ArgumentOutOfRangeException(nameof(request.Status))
            };

            var volumes = request.Volumes
                .Select(v => new UpdateReleaseVolumeInput(
                 v.VolumeNumber,
                 v.Tracks.Select(t => new UpdateReleaseTrackInput(
                     t.TrackId,
                     t.TrackNumber
                 )).ToList()
             ))
             .ToList();

            var contributions = request.Contributions
                .SelectMany(c => c.RoleIds.Select(roleId =>
                    new UpdateReleaseContributionInput(
                        c.ContributorId,
                        roleId
                    )))
                .ToList();



            var result = await _mediator.Send(
                new UpdateReleaseCommand(
                    id,
                    request.Title,
                    request.Version,
                    request.EAN,
                    request.ReleaseDate,
                    request.GenreId,
                    request.LanguageId,
                    status,
                    volumes,
                    contributions),
                cancellationToken);


            if (!result)
                return NotFound();

            return NoContent();
        }

        [HttpDelete("{id:guid}")]
        [Authorize(Roles = "Admin,Content creator")]
        public async Task<IActionResult> DeleteRelease(Guid id, CancellationToken cancellationToken)
        {
            var result = await _mediator.Send(
                new DeleteReleaseCommand(id),
                cancellationToken);

            if (!result)
                return NotFound();

            return NoContent();
        }

        [HttpPost("{id:guid}/withdraw")]
        [Authorize(Roles = "Admin,Content creator")]
        public async Task<IActionResult> Withdraw(Guid id)
        {
            var result = await _mediator.Send(new WithdrawReleaseCommand(id));
            return result ? Ok() : BadRequest("Release cannot be withdrawn in its current state.");
        }
    }
}
