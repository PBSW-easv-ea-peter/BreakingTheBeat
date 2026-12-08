using PodcastCatalogService.Contracts.Language;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PodcastCatalog.Features.Languages.GetAll;

namespace PodcastCatalogService.Controllers
{
    [Route("api/podcasts/[controller]")]
    [Authorize(AuthenticationSchemes = "Bearer")]
    [ApiController]
    public class LanguageController : ControllerBase
    {
        private readonly IMediator _mediator;

        public LanguageController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpGet]
        public async Task<ActionResult<List<LanguageDetailsResponse>>> Get(CancellationToken cancellationToken)
        {
            var result = await _mediator.Send(new GetAllLanguagesQuery(), cancellationToken);
            var languages = result.Select(l => new LanguageDetailsResponse
            {
                Id = l.Id,
                Name = l.Name,
                ISO = l.ISO // Mapper direkte fra LanguageDTO.ISO
            }).ToList();
            return Ok(languages);
        }
    }
}
