using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Models;
using PrintTrack.Data;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using PrintTrack.Services;
using System.Web;
using Microsoft.Extensions.Caching.Memory;

namespace PrintTrack.Controllers
{
    public class LoginController : Controller
    {
        private readonly ApplicationDBContext _context;
        private readonly IEmailServices _emailService;
        private readonly IMemoryCache _memoryCache;
        private readonly ILogger<LoginController> _logger;
        private readonly IMFAService _mfaService;
        private readonly SessionActivityService _sessionActivity;

        private const string TrustedDeviceCookieName = "PrintTrack.TrustedDevice";
        private const int TrustedDeviceDays = 14;

        private static readonly MemoryCacheEntryOptions _failedAttemptOptions = new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15)
        };

        public LoginController(ApplicationDBContext context, IEmailServices emailServices, IMemoryCache memoryCache, IMFAService mfaService, ILogger<LoginController> logger, SessionActivityService sessionActivity)
        {
            _context = context;
            _emailService = emailServices;
            _memoryCache = memoryCache;
            _mfaService = mfaService;
            _logger = logger;
            _sessionActivity = sessionActivity;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(bool expired = false)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin") || User.IsInRole("Owner"))
                {
                    return RedirectToAction("Dashboard", "Admin");
                }
                else if (User.IsInRole("Staff"))
                {
                    return RedirectToAction("Sales", "Staff");
                }
            }

            ViewBag.SessionExpired = expired;
            if (TempData["AccountDeactivatedMessage"] is string deactivatedMessage)
            {
                ModelState.AddModelError(string.Empty, deactivatedMessage);
            }
            return View(new User());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ModelState.AddModelError(string.Empty, "Incorrect username or password.");
                return View(new User());
            }

            var trimmedUsername = username.Trim();
            var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString();
            var attemptKey = $"login-attempts:{username}:{remoteIp}";
            var attempts = _memoryCache.GetOrCreate<int>(attemptKey, e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
                return 0;
            });
            if (attempts >= 5)
            {
                await RecordAuthAuditAsync(
                    action: $"Blocked login attempt for \"{trimmedUsername}\" (rate limit exceeded).",
                    entityType: "Auth",
                    entityId: null,
                    reason: "Account locked after repeated failed attempts",
                    afterValues: new { Outcome = "LockedOut", AttemptCount = attempts, RemoteIp = remoteIp },
                    explicitUserId: null,
                    explicitUsername: trimmedUsername);

                ModelState.AddModelError("", "Too many failed login attempts. Try again later.");
                return View(new User());
            }

            var auth_user = await _context.Users
                .FirstOrDefaultAsync(users => !users.IsDeleted && (users.user_email == username || users.username == username));

            if (auth_user == null || !BCrypt.Net.BCrypt.Verify(password, auth_user.password))
            {
                var nextAttempts = attempts + 1;
                await RecordAuthAuditAsync(
                    action: $"Failed login attempt for \"{auth_user?.username ?? trimmedUsername}\".",
                    entityType: "Auth",
                    entityId: auth_user?.Id.ToString(),
                    reason: auth_user == null ? "Unknown account" : "Invalid password",
                    afterValues: new { Outcome = "Failed", AttemptCount = nextAttempts, RemoteIp = remoteIp },
                    explicitUserId: auth_user?.Id,
                    explicitUsername: auth_user?.username ?? trimmedUsername);

                ModelState.AddModelError("", "Incorrect username or password.");
                _memoryCache.Set(attemptKey, nextAttempts, _failedAttemptOptions);
                return View(new User());
            }

            // Reject deactivated accounts after credential check
            if (!auth_user.IsActive)
            {
                await RecordAuthAuditAsync(
                    action: $"Rejected login attempt for deactivated account \"{auth_user.username}\".",
                    entityType: "Auth",
                    entityId: auth_user.Id.ToString(),
                    reason: "Account deactivated",
                    afterValues: new { Outcome = "Rejected", IsActive = false, RemoteIp = remoteIp },
                    explicitUserId: auth_user.Id,
                    explicitUsername: auth_user.username);

                ModelState.AddModelError("", "Your account has been deactivated by an administrator. Please contact your administrator for assistance.");
                return View(new User());
            }

            // Clear failed attempts on successful login
            _memoryCache.Remove(attemptKey);

            if (auth_user.IsMFARequired)
            {
                if (await TryValidateTrustedDeviceAsync(auth_user.Id))
                {
                    await RecordLoginAuditAsync(auth_user, mfaVerified: true, trustedDeviceUsed: true);
                    await SignInUser(auth_user);

                    if (auth_user.MustChangePassword)
                    {
                        return RedirectToAction(nameof(ChangePassword));
                    }

                    if (auth_user.user_role == "Admin" || auth_user.user_role == "Owner")
                    {
                        return RedirectToAction("Dashboard", "Admin");
                    }
                    else if (auth_user.user_role == "Staff")
                    {
                        return RedirectToAction("Sales", "Staff");
                    }

                    return RedirectToAction("Login", "Login");
                }

                try
                {
                    await _mfaService.GenerateAndSendMFACodeAsync(auth_user.Id, auth_user.user_email);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send MFA verification email for user {UserId}", auth_user.Id);
                    ModelState.AddModelError("", "Unable to send the verification code email right now. Please try again in a moment.");
                    return View(new User { username = username });
                }

                _memoryCache.Set($"mfa-pending:{auth_user.Id}", new {auth_user.Id, auth_user.username, auth_user.user_email},
                    new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10)});

                var mfaViewModel = new MFAVerificationViewModel
                {
                    UserId = auth_user.Id,
                    Username = auth_user.username,
                    MaskEmail = MaskEmail(auth_user.user_email),
                    MFAType = "Email",

                };

                return RedirectToAction("VerifyMFA", new {userId = auth_user.Id });
            }

            await RecordLoginAuditAsync(auth_user, mfaVerified: false);
            await SignInUser(auth_user);

            if (auth_user.MustChangePassword)
            {
                return RedirectToAction(nameof(ChangePassword));
            }

            if (auth_user.user_role == "Admin" || auth_user.user_role == "Owner")
            {
                return RedirectToAction("Dashboard", "Admin");
            }
            else if (auth_user.user_role == "Staff")
            {
                return RedirectToAction("Sales", "Staff");
            }

            return RedirectToAction("Login", "Login");
        }


        //GET: /Login/VerifyMFA
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> VerifyMFA(int userId)
        {
            var pendingAuth = _memoryCache.Get($"mfa-pending:{userId}");
            if (pendingAuth == null)
            { 
                return RedirectToAction("Login", "Login");
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted);
            if (user == null)
            {
                return RedirectToAction("Login", "Login");
            }

            if (TempData["MFAError"] is string mfaError && !string.IsNullOrWhiteSpace(mfaError))
            {
                ModelState.AddModelError("", mfaError);
            }

            var mfaViewModel = new MFAVerificationViewModel
            {
                UserId = user.Id,
                Username = user.username,
                MaskEmail = MaskEmail(user.user_email),
                MFAType = "Email",
                AllowRememberDevice = !user.MustChangePassword
            };
            return View(mfaViewModel);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ResendMFACode(int userId)
        {
            var pendingAuth = _memoryCache.Get($"mfa-pending:{userId}");
            if (pendingAuth == null)
            {
                return RedirectToAction("Login", "Login");
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted);
            if (user == null)
            {
                return RedirectToAction("Login", "Login");
            }

            try
            {
                await _mfaService.GenerateAndSendMFACodeAsync(user.Id, user.user_email);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to resend MFA verification email for user {UserId}", user.Id);
                TempData["MFAError"] = "Unable to resend the verification code email right now. Please try again in a moment.";
                return RedirectToAction("VerifyMFA", new { userId = user.Id });
            }

            _memoryCache.Set($"mfa-pending:{user.Id}", new { user.Id, user.username, user.user_email },
                new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10) });

            return RedirectToAction("VerifyMFA", new { userId = user.Id });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyMFA(MFAVerificationViewModel model)
        {
            var pendngAuth = _memoryCache.Get($"mfa-pending:{model.UserId}");
            if (pendngAuth == null)
            {
                ModelState.AddModelError("", "Session expired. Please log in again.");
                return RedirectToAction("Login", "Login");
            }

            if (string.IsNullOrWhiteSpace(model.VerificationCode))
            {
                ModelState.AddModelError("", "Please enter the verification code.");
                return View(model);
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == model.UserId && !u.IsDeleted);
            if (user == null)
            {
                ModelState.AddModelError("", "User not found.");
                return RedirectToAction("Login", "Login");
            }

            var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString();
            var isValid = await _mfaService.VerifyMFACodeAsync(model.UserId, model.VerificationCode);

            if (!isValid)
            {
                await RecordAuthAuditAsync(
                    action: $"Failed MFA verification for \"{user.username}\".",
                    entityType: "Auth",
                    entityId: user.Id.ToString(),
                    reason: "Invalid or expired verification code",
                    afterValues: new { Outcome = "MFAFailed", RemoteIp = remoteIp },
                    explicitUserId: user.Id,
                    explicitUsername: user.username);

                ModelState.AddModelError("VerificationCode", "Invalid or expired verification code.");
                model.MaskEmail = MaskEmail(user.user_email);
                model.AllowRememberDevice = !user.MustChangePassword;
                return View(model);
            }

            // Re-check account is still active (may have been deactivated while MFA was pending)
            if (!user.IsActive)
            {
                await RecordAuthAuditAsync(
                    action: $"Rejected MFA login for deactivated account \"{user.username}\".",
                    entityType: "Auth",
                    entityId: user.Id.ToString(),
                    reason: "Account deactivated",
                    afterValues: new { Outcome = "Rejected", IsActive = false, RemoteIp = remoteIp },
                    explicitUserId: user.Id,
                    explicitUsername: user.username);

                _memoryCache.Remove($"mfa-pending:{model.UserId}");
                TempData["AccountDeactivatedMessage"] = "Your account has been deactivated by an administrator. Please contact your administrator for assistance.";
                return RedirectToAction("Login", "Login");
            }

            _memoryCache.Remove($"mfa-pending:{model.UserId}");

            var shouldRememberDevice = model.RememberDevice && !user.MustChangePassword;
            if (shouldRememberDevice)
            {
                await IssueTrustedDeviceAsync(user);
            }

            await RecordLoginAuditAsync(user, mfaVerified: true, trustedDeviceIssued: shouldRememberDevice);
            await SignInUser(user);
            if (user.MustChangePassword)
            {
                return RedirectToAction(nameof(ChangePassword));
            }

            if (user.user_role == "Admin" || user.user_role == "Owner")
            {
                return RedirectToAction("Dashboard", "Admin");
            }
            else if (user.user_role == "Staff")
            {
                return RedirectToAction("Sales", "Staff");
            }
            
            return RedirectToAction("Login", "Login");
        }

        private async Task SignInUser(User user)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, user.username),
                new Claim(ClaimTypes.Email, user.user_email),
                new Claim(ClaimTypes.Role, user.user_role),
                new Claim("UserId", user.Id.ToString()),
                new Claim("MustChangePassword", user.MustChangePassword.ToString()),
                new Claim("SessionId", _sessionActivity.StartSession())
            };
            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var authProperties = new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(SessionActivityService.TimeoutSeconds)
            };
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(claimsIdentity), authProperties);
        }

        private static string ComputeSha256Hex(string input)
        {
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hash = sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(hash);
        }

        private async Task<bool> TryValidateTrustedDeviceAsync(int userId)
        {
            if (!Request.Cookies.TryGetValue(TrustedDeviceCookieName, out var rawToken) ||
                string.IsNullOrWhiteSpace(rawToken))
            {
                return false;
            }

            var tokenHash = ComputeSha256Hex(rawToken);
            var nowUtc = DateTime.UtcNow;

            var trustedDevice = await _context.TrustedDevices
                .FirstOrDefaultAsync(td =>
                    td.UserId == userId &&
                    td.TokenHash == tokenHash &&
                    td.RevokedAtUtc == null &&
                    td.ExpiresAtUtc > nowUtc);

            if (trustedDevice == null)
            {
                return false;
            }

            trustedDevice.LastUsedAtUtc = nowUtc;
            await _context.SaveChangesAsync();
            return true;
        }

        private async Task IssueTrustedDeviceAsync(User user)
        {
            var tokenBytes = new byte[32];
            System.Security.Cryptography.RandomNumberGenerator.Fill(tokenBytes);
            var rawToken = Convert.ToBase64String(tokenBytes)
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('=');

            var nowUtc = DateTime.UtcNow;
            var expiresUtc = nowUtc.AddDays(TrustedDeviceDays);
            var userAgent = Request.Headers["User-Agent"].FirstOrDefault();
            if (!string.IsNullOrEmpty(userAgent) && userAgent.Length > 256)
            {
                userAgent = userAgent.Substring(0, 256);
            }

            _context.TrustedDevices.Add(new TrustedDevice
            {
                UserId = user.Id,
                TokenHash = ComputeSha256Hex(rawToken),
                CreatedAtUtc = nowUtc,
                ExpiresAtUtc = expiresUtc,
                LastUsedAtUtc = nowUtc,
                UserAgent = userAgent,
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });

            await _context.SaveChangesAsync();

            Response.Cookies.Append(TrustedDeviceCookieName, rawToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                IsEssential = true,
                Expires = new DateTimeOffset(expiresUtc, TimeSpan.Zero)
            });
        }

        private async Task RevokeTrustedDevicesForUserAsync(int userId)
        {
            var nowUtc = DateTime.UtcNow;
            var activeDevices = await _context.TrustedDevices
                .Where(td => td.UserId == userId && td.RevokedAtUtc == null)
                .ToListAsync();

            foreach (var device in activeDevices)
            {
                device.RevokedAtUtc = nowUtc;
            }

            Response.Cookies.Delete(TrustedDeviceCookieName);
        }

        private async Task RecordLoginAuditAsync(User user, bool mfaVerified, bool trustedDeviceUsed = false, bool trustedDeviceIssued = false)
        {
            var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString();
            var action = trustedDeviceUsed
                ? "Successful login (trusted device)."
                : mfaVerified
                    ? (trustedDeviceIssued
                        ? $"Successful login (MFA verified; device trusted for {TrustedDeviceDays} days)."
                        : "Successful login (MFA verified).")
                    : "Successful login.";

            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: null,
                action: action,
                entityType: "Auth",
                entityId: user.Id.ToString(),
                afterValues: new
                {
                    Outcome = "Success",
                    Role = user.user_role,
                    MfaVerified = mfaVerified,
                    TrustedDeviceUsed = trustedDeviceUsed,
                    TrustedDeviceIssued = trustedDeviceIssued,
                    RemoteIp = remoteIp
                },
                explicitUserId: user.Id,
                explicitUsername: user.username));
            await _context.SaveChangesAsync();
        }

        private async Task RecordAuthAuditAsync(
            string action,
            string entityType,
            string? entityId,
            string? reason,
            object? afterValues,
            int? explicitUserId,
            string? explicitUsername)
        {
            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: null,
                action: action,
                entityType: entityType,
                entityId: entityId,
                reason: reason,
                afterValues: afterValues,
                explicitUserId: explicitUserId,
                explicitUsername: explicitUsername));
            await _context.SaveChangesAsync();
        }

        [Authorize]
        [HttpGet]
        public IActionResult ChangePassword()
        {
            return View(new ChangePasswordViewModel());
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var userIdClaim = User.FindFirst("UserId");
            if (userIdClaim == null || !int.TryParse(userIdClaim.Value, out var userId))
            {
                return RedirectToAction(nameof(Login));
            }

            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return RedirectToAction(nameof(Login));
            }

            if (!BCrypt.Net.BCrypt.Verify(model.CurrentPassword, user.password))
            {
                await RecordAuthAuditAsync(
                    action: $"Failed password change attempt for \"{user.username}\".",
                    entityType: "User",
                    entityId: user.Id.ToString(),
                    reason: "Current password is incorrect",
                    afterValues: new { Outcome = "Failed" },
                    explicitUserId: user.Id,
                    explicitUsername: user.username);

                ModelState.AddModelError(nameof(model.CurrentPassword), "Current password is incorrect.");
                return View(model);
            }

            var previousMustChange = user.MustChangePassword;
            user.password = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
            user.MustChangePassword = false;
            await RevokeTrustedDevicesForUserAsync(user.Id);

            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: User,
                action: $"Changed password for account \"{user.username}\".",
                entityType: "User",
                entityId: user.Id.ToString(),
                reason: previousMustChange ? "Required initial password change" : "User-initiated password change",
                beforeValues: new { MustChangePassword = previousMustChange },
                afterValues: new { PasswordChanged = true, MustChangePassword = false },
                explicitUserId: user.Id,
                explicitUsername: user.username));

            await _context.SaveChangesAsync();
            await SignInUser(user);

            if (user.user_role == "Admin" || user.user_role == "Owner")
            {
                return RedirectToAction("Dashboard", "Admin");
            }

            return RedirectToAction("Sales", "Staff");
        }

        private string MaskEmail(string email)
        {
           if(string.IsNullOrEmpty(email))
                return string.Empty;

           var parts = email.Split('@');
            if (parts.Length != 2)
                return email;

           var localPart = parts[0];
           var domainPart = parts[1];
           
           if (localPart.Length <= 2)
                return $"{localPart[0]}***@{domainPart}";
           var visibleChars = localPart.Substring(0, 2);
           var maskedPart = new string('*', localPart.Length - 2);
           return $"{visibleChars}{maskedPart}@{domainPart}";
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                var currentUserId = AuditLogHelper.TryParseUserId(User);
                _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                    actor: User,
                    action: "User logged out.",
                    entityType: "Auth",
                    entityId: currentUserId?.ToString(),
                    afterValues: new
                    {
                        Outcome = "LoggedOut",
                        RemoteIp = HttpContext.Connection.RemoteIpAddress?.ToString()
                    }));
                await _context.SaveChangesAsync();
            }

            _sessionActivity.Remove(User.FindFirst("SessionId")?.Value);
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login", "Login");
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Activity()
        {
            return Ok();
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            // Prevent authenticated users from using the Forgot Password flow
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin") || User.IsInRole("Owner"))
                {
                    return RedirectToAction("Dashboard", "Admin");
                }
                else if (User.IsInRole("Staff"))
                {
                    return RedirectToAction("Sales", "Staff");
                }

                return RedirectToAction("Login", "Login");
            }

            return View();
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string user_email)
        {
            // Prevent authenticated users from using the Forgot Password flow
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole("Admin") || User.IsInRole("Owner"))
                {
                    return RedirectToAction("Dashboard", "Admin");
                }
                else if (User.IsInRole("Staff"))
                {
                    return RedirectToAction("Sales", "Staff");
                }

                return RedirectToAction("Login", "Login");
            }

            if (string.IsNullOrWhiteSpace(user_email))
            {
                ModelState.AddModelError("", "Please enter your email address.");
                return View();
            }

            var user = await _context.Users.FirstOrDefaultAsync(u => u.user_email == user_email && !u.IsDeleted);
            if (user == null)
            {
                ViewBag.Message = "If that email exists in our system, an email with reset instructions has been sent.";
                return View();
            }

            // Replace the token generation section in ForgotPassword POST with:
            var tokenBytes = new byte[32];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(tokenBytes);
            }
            var tokenPlain = Convert.ToBase64String(tokenBytes); // token sent by email
            // Hash token before storing
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hashedToken = Convert.ToBase64String(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(tokenPlain)));

            user.passwordResetToken = hashedToken;
            user.passwordResetTokenExpiration = DateTime.UtcNow.AddHours(1);

            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: null,
                action: $"Password reset requested for account \"{user.username}\".",
                entityType: "User",
                entityId: user.Id.ToString(),
                reason: "Forgot password request",
                afterValues: new
                {
                    ResetTokenIssued = true,
                    RemoteIp = HttpContext.Connection.RemoteIpAddress?.ToString()
                },
                explicitUserId: user.Id,
                explicitUsername: user.username));

            await _context.SaveChangesAsync();

            // Build callback using url-safe encoding
            var callbackURL = Url.Action("ResetPassword", "Login", new { token = tokenPlain, email = user_email }, Request.Scheme);

            var body = $@"
                <p>Hello {user.username},</p>
                <p>You requested a password reset. Click the link below to reset your password. This link expires in 1 hour.</p>
                <p><a href=""{callbackURL}"">Reset your password</a></p>
                <p>If you didn't request this, you can safely ignore this email.</p>";

            // send email (log failures)
            try
            {
                await _emailService.SendEmailAsync(user.user_email, "Password reset request", body);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send password reset email to {Email}", user.user_email);
                // Optionally, return error to user in development
                if (!User.Identity?.IsAuthenticated == true)
                {
                    ModelState.AddModelError("", "Failed to send reset email. Please contact support.");
                    return View();
                }
            }

            ViewBag.Message = "If that email exists in our system, an email with reset instructions has been sent.";
            return View();

        }
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ResetPassword(string token, string email)
        {
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(email))
            {
                return RedirectToAction("Login");
            }

            // Hash the incoming token so it can be compared to the stored hashed token
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hashedToken = Convert.ToBase64String(sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(token)));

            var user = await _context.Users.FirstOrDefaultAsync(u => u.user_email == email && u.passwordResetToken == hashedToken && !u.IsDeleted);
            if (user == null || user.passwordResetTokenExpiration == null || user.passwordResetTokenExpiration < DateTime.UtcNow)
            {
                ViewBag.Message = "Invalid or expired password reset token.";
                return View("Login");
            }
            var model = new ResetPasswordViewModel
            {
                user_email = email,
                token = token
            };
            return View(model);
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);        
            }

            // In ResetPassword POST, verify incoming token by hashing and comparing:
            if (string.IsNullOrWhiteSpace(model.token) || string.IsNullOrWhiteSpace(model.user_email))
            {
                ModelState.AddModelError("", "Invalid token or email.");
                return View(model);
            }
            using var sha256Verify = System.Security.Cryptography.SHA256.Create();
            var hashedIncoming = Convert.ToBase64String(sha256Verify.ComputeHash(System.Text.Encoding.UTF8.GetBytes(model.token)));
            var user = await _context.Users.FirstOrDefaultAsync(u => u.user_email == model.user_email && u.passwordResetToken == hashedIncoming && !u.IsDeleted);
            if (user == null || user.passwordResetTokenExpiration == null || user.passwordResetTokenExpiration < DateTime.UtcNow)
            {
                var attemptedEmail = model.user_email.Trim();
                await RecordAuthAuditAsync(
                    action: $"Failed password reset attempt for \"{attemptedEmail}\".",
                    entityType: "Auth",
                    entityId: user?.Id.ToString(),
                    reason: "Invalid or expired password reset token",
                    afterValues: new
                    {
                        Outcome = "Failed",
                        RemoteIp = HttpContext.Connection.RemoteIpAddress?.ToString()
                    },
                    explicitUserId: user?.Id,
                    explicitUsername: user?.username ?? attemptedEmail);

                ViewBag.Message = "Invalid or expired password reset token.";
                return View(model);
            }

            var previousMustChange = user.MustChangePassword;
            user.password = BCrypt.Net.BCrypt.HashPassword(model.password);
            user.passwordResetToken = null;
            user.passwordResetTokenExpiration = null;
            await RevokeTrustedDevicesForUserAsync(user.Id);

            _context.AuditLogs.Add(AuditLogHelper.CreateEntry(
                actor: null,
                action: $"Completed password reset for account \"{user.username}\".",
                entityType: "User",
                entityId: user.Id.ToString(),
                reason: "Password reset via email token",
                beforeValues: new { MustChangePassword = previousMustChange },
                afterValues: new
                {
                    PasswordReset = true,
                    MustChangePassword = user.MustChangePassword,
                    RemoteIp = HttpContext.Connection.RemoteIpAddress?.ToString()
                },
                explicitUserId: user.Id,
                explicitUsername: user.username));

            await _context.SaveChangesAsync();

            TempData["ResetSuccess"] = "Password updated. Please log in with your new password.";
            return RedirectToAction("Login");

        }

    }
}
