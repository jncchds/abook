using ABook.Core.Localization;
using Microsoft.AspNetCore.Mvc;

namespace ABook.Api.Controllers;

/// <summary>The languages abook supports (UI and agent prompts). Anonymous: the login page needs them too.</summary>
[ApiController]
[Route("api/languages")]
public class LanguagesController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() =>
        Ok(SupportedLanguages.All.Select(l => new { l.Code, l.EnglishName, l.NativeName, l.Names, l.Aliases }));
}
