using Microsoft.AspNetCore.Mvc;
using PrintTrack.Models;
using System.Diagnostics;


namespace PrintTrack.Controllers
{
    public class HomeController : Controller
    {
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error(int? statusCode = null)
        {
            var activity = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            var errorViewModel = new ErrorViewModel
            {
                RequestId = activity,
                StatusCode = statusCode ?? 500,
                ErrorMessage = statusCode switch
                {
                    403 => "Forbidden: You don't have permission to access this resource.",
                    404 => "Not Found: The requested resource could not be found.",
                    429 => "Too Many Requests: You have sent too many requests in a given amount of time.",
                    _ => "An unexpected error occurred. Please try again later."

                }
            };
            return View("~/Views/Shared/Error.cshtml", errorViewModel);
        }
    }
}
