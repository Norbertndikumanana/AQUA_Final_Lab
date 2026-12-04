using Aqua.Models;
using Aqua.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Aqua.Filters
{
    // [RequirePermission(Permissions.ViewReports)] on a controller or action.
    // Checks the user's effective permissions (role + overrides) from the database.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class RequirePermissionAttribute : Attribute, IAuthorizationFilter
    {
        private readonly string[] _anyOf;

        public RequirePermissionAttribute(params string[] anyOf)
        {
            _anyOf = anyOf;
        }

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            if (context.HttpContext.User.Identity?.IsAuthenticated != true)
            {
                context.Result = new ChallengeResult();
                return;
            }
            var me = context.HttpContext.RequestServices.GetRequiredService<CurrentUser>();
            if (!_anyOf.Any(me.Has))
                context.Result = new ForbidResult();
        }
    }

    // Runs before every action:
    //  - signs out deleted / disabled accounts
    //  - maintenance mode (only admins can use the system)
    //  - "submit your first project" gate (ACTIVE_FIRST_PROJECT_REQUIRED)
    public class AccountGateFilter : IAsyncActionFilter
    {
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;

        public AccountGateFilter(CurrentUser me, SettingsService settings)
        {
            _me = me;
            _settings = settings;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var controller = context.RouteData.Values["controller"]?.ToString() ?? "";
            var action = context.RouteData.Values["action"]?.ToString() ?? "";
            var http = context.HttpContext;

            if (http.User.Identity?.IsAuthenticated == true)
            {
                var user = _me.User;
                if (user == null || !user.IsActive)
                {
                    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    context.Result = new RedirectToActionResult("Login", "Account", null);
                    return;
                }

                // Maintenance: everyone except user managers sees the maintenance page
                if (_settings.GetBool("MaintenanceMode") && !_me.Has(Permissions.ManageUsers)
                    && !(controller == "Home" && action == "Maintenance") && controller != "Account")
                {
                    context.Result = new RedirectToActionResult("Maintenance", "Home", null);
                    return;
                }

                // First-project gate: only the gate screen, New Project, Settings and Logout are allowed
                if (user.AccountStatus == AccountStatus.ActiveFirstProjectRequired)
                {
                    var allowed = controller == "Account"
                                  || (controller == "Projects" && new[] { "Create", "Details", "Download", "Edit", "Submit", "Delete", "DeleteDocument" }.Contains(action))
                                  || (controller == "Home" && (action == "Error" || action == "StatusCodePage"));
                    if (!allowed)
                    {
                        context.Result = new RedirectToActionResult("FirstProject", "Account", null);
                        return;
                    }
                }
            }
            else if (_settings.GetBool("MaintenanceMode") && controller != "Account" && !(controller == "Home" && action == "Maintenance"))
            {
                // Visitors see the maintenance page too (sign-in stays reachable for admins)
                if (!(controller == "Home" && action == "Index"))
                {
                    context.Result = new RedirectToActionResult("Maintenance", "Home", null);
                    return;
                }
            }

            await next();
        }
    }
}
