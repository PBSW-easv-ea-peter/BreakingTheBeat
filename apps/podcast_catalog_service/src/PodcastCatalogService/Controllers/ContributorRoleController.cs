using PodcastCatalogService.Contracts.ContributionRole;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PodcastCatalog.Features.ContributorRoles.GetAll;

namespace PodcastCatalogService.Controllers
{
    [Route("api/podcasts/[controller]")]
    [ApiController]
    [Authorize(AuthenticationSchemes = "Bearer")]
    public class ContributorRoleController : ControllerBase
    {
        private readonly IMediator _mediator;
        public ContributorRoleController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Content creator,Quality controller")]
        public async Task<IActionResult> GetContributorRoles(CancellationToken cancellationToken)
        {
            var result = await _mediator.Send(new GetAllContributionRolesQuery(), cancellationToken);

            var responses = result.Select(r => new ContributionRoleResponse
            {
                Id = r.Id,
                Name = r.Name,
                Description = r.Description
            }).ToList();
            return Ok(responses);
        }
    }
}
