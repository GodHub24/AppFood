using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using ServerFood.Data;
using ServerFood.DTOs;
using ServerFood.Helpers;
using ServerFood.Models;
using ServerFood.Services;

namespace ServerFood.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public sealed class AuthController : ControllerBase
    {
        private static readonly Regex StrongPasswordRegex = new(
            pattern: @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^a-zA-Z\d]).{10,128}$",
            options: RegexOptions.Compiled);

        private readonly AppDbContext _dbContext;
        private readonly ITokenService _tokenService;
        private readonly IUserSecurityService _userSecurityService;
        private readonly ISensitiveDataProtector _protector;
        private readonly ILogger<AuthController> _logger;

        public AuthController(
            AppDbContext dbContext,
            ITokenService tokenService,
            IUserSecurityService userSecurityService,
            ISensitiveDataProtector protector,
            ILogger<AuthController> logger)
        {
            _dbContext = dbContext;
            _tokenService = tokenService;
            _userSecurityService = userSecurityService;
            _protector = protector;
            _logger = logger;
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterUserRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            if (!string.Equals(request.Password, request.ConfirmPassword, StringComparison.Ordinal))
            {
                return BadRequest(new { message = "Passwords do not match." });
            }

            if (!StrongPasswordRegex.IsMatch(request.Password))
            {
                return BadRequest(new
                {
                    message = "Password must be at least 10 chars and include upper/lowercase, digit, and special character."
                });
            }

            DateTime now = DateTime.UtcNow.Date;
            if (request.BirthDate.Date > now.AddYears(-13) || request.BirthDate.Date < now.AddYears(-120))
            {
                return BadRequest(new { message = "Invalid birth date." });
            }

            string normalizedEmail = InputSanitizer.Clean(request.Email, 200).ToLowerInvariant();
            string nickname = InputSanitizer.Clean(request.Nickname, 20);
            string normalizedNickname = nickname.ToLowerInvariant();

            bool emailExists = await _dbContext.Users.AnyAsync(
                x => x.Email.ToLower() == normalizedEmail,
                cancellationToken);

            if (emailExists)
            {
                return Conflict(new { message = "A user with this email already exists." });
            }

            bool nicknameExists = await _dbContext.Users.AnyAsync(
                x => x.Nickname.ToLower() == normalizedNickname,
                cancellationToken);

            if (nicknameExists)
            {
                return Conflict(new { message = "This nickname is already taken." });
            }

            List<string> diseases = InputSanitizer.CleanList(request.Diseases, maxItems: 40, maxItemLength: 80);
            List<string> allergens = InputSanitizer.CleanList(request.Allergens, maxItems: 40, maxItemLength: 80);

            User user = new()
            {
                FullName = InputSanitizer.Clean(request.FullName, 200),
                Nickname = nickname,
                Gender = InputSanitizer.Clean(request.Gender, 30),
                BirthDate = request.BirthDate.Date,
                Phone = _protector.Protect(InputSanitizer.Clean(request.Phone, 32)),
                Email = normalizedEmail,
                PasswordHash = PasswordHelper.HashPassword(request.Password),
                Height = request.Height,
                Weight = request.Weight,
                Goal = InputSanitizer.Clean(request.Goal, 200),
                SportActivity = InputSanitizer.Clean(request.SportActivity, 200),
                ReceiveAds = request.ReceiveAds,
                DiseasesJson = _protector.ProtectAsJson(diseases),
                AllergensJson = _protector.ProtectAsJson(allergens),
                Role = "User"
            };

            _dbContext.Users.Add(user);
            await _dbContext.SaveChangesAsync(cancellationToken);

            string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            TokenPayload tokens = await _tokenService.IssueTokensAsync(user, ip, cancellationToken);

            _logger.LogInformation("SecurityEvent={Event} UserId={UserId} Nickname={Nickname}",
                "UserRegistered", user.Id, user.Nickname);

            return Ok(new RegisterUserResponse
            {
                Message = "Registration completed.",
                UserId = user.Id,
                Nickname = user.Nickname,
                Tokens = tokens
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("signin")]
        public async Task<IActionResult> SignIn([FromBody] SignInRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            string login = InputSanitizer.Clean(request.ResolveLogin(), 200).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(login))
            {
                return BadRequest(new { message = "Provide email, nickname, or full name." });
            }

            User? user = await FindUserByLoginAsync(login, cancellationToken);
            if (user is null)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(70, 170)), cancellationToken);
                return Unauthorized(new { message = "Invalid credentials." });
            }

            LockoutStatus status = await _userSecurityService.GetLockoutStatusAsync(user.Id, cancellationToken);
            if (status.IsLockedOut)
            {
                string loginFingerprint = FingerprintForLog(login);
                _logger.LogWarning("SecurityEvent={Event} UserId={UserId} Login={Login}",
                    "LockedOutLoginAttempt", user.Id, loginFingerprint);
                return StatusCode(StatusCodes.Status423Locked, new
                {
                    message = "Too many failed login attempts. Try again later."
                });
            }

            if (!PasswordHelper.VerifyPassword(request.Password, user.PasswordHash))
            {
                await _userSecurityService.RegisterFailedLoginAsync(user.Id, cancellationToken);
                _logger.LogWarning("SecurityEvent={Event} Login={Login}", "FailedLogin", FingerprintForLog(login));
                return Unauthorized(new { message = "Invalid credentials." });
            }

            await _userSecurityService.RegisterSuccessfulLoginAsync(user.Id, cancellationToken);
            user.LastLoginAtUtc = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            TokenPayload tokens = await _tokenService.IssueTokensAsync(user, ip, cancellationToken);

            _logger.LogInformation("SecurityEvent={Event} UserId={UserId}", "SuccessfulLogin", user.Id);

            return Ok(new SignInResponse
            {
                Message = "Sign-in successful.",
                UserId = user.Id,
                Nickname = user.Nickname,
                FullName = user.FullName,
                Email = user.Email,
                Phone = _protector.Unprotect(user.Phone),
                Gender = user.Gender,
                Height = user.Height,
                Weight = user.Weight,
                Goal = user.Goal,
                SportActivity = user.SportActivity,
                Diseases = _protector.UnprotectJsonStringList(user.DiseasesJson),
                Allergens = _protector.UnprotectJsonStringList(user.AllergensJson),
                Tokens = tokens
            });
        }

        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [HttpPost("refresh")]
        public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            string refreshToken = request.RefreshToken.Trim();
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return Unauthorized(new { message = "Refresh token is required." });
            }

            string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            TokenPayload? rotated = await _tokenService.RotateRefreshTokenAsync(refreshToken, ip, cancellationToken);
            if (rotated is null)
            {
                _logger.LogWarning("SecurityEvent={Event} Ip={Ip}", "InvalidRefreshToken", ip);
                return Unauthorized(new { message = "Session is invalid." });
            }

            return Ok(new TokenRefreshResponse
            {
                Message = "Session refreshed.",
                Tokens = rotated
            });
        }

        [Authorize]
        [EnableRateLimiting("auth")]
        [HttpPost("revoke")]
        public async Task<IActionResult> Revoke([FromBody] RevokeTokenRequest request, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return ValidationProblem(ModelState);
            }

            int userId = GetCurrentUserId();
            if (userId <= 0)
            {
                return Unauthorized(new { message = "Invalid session." });
            }

            bool revoked = await _tokenService.RevokeRefreshTokenAsync(
                userId,
                request.RefreshToken.Trim(),
                reason: "Manual revoke",
                cancellationToken);

            if (!revoked)
            {
                return NotFound(new { message = "Token not found or already revoked." });
            }

            _logger.LogInformation("SecurityEvent={Event} User={UserId}", "RefreshTokenRevoked", userId);
            return Ok(new { message = "Session revoked." });
        }

        [AllowAnonymous]
        [EnableRateLimiting("api")]
        [HttpGet("metadata")]
        public async Task<IActionResult> GetMetadata(CancellationToken cancellationToken)
        {
            var diseases = await _dbContext.Diseases
                .OrderBy(x => x.Name)
                .Select(x => new
                {
                    id = x.Id,
                    name = x.Name
                })
                .ToListAsync(cancellationToken);

            var allergens = await _dbContext.Allergens
                .OrderBy(x => x.Name)
                .Select(x => new
                {
                    id = x.Id,
                    name = x.Name
                })
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                diseases,
                allergens
            });
        }

        private int GetCurrentUserId()
        {
            string? raw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("sub")?.Value;

            return int.TryParse(raw, out int userId) ? userId : 0;
        }

        private async Task<User?> FindUserByLoginAsync(string login, CancellationToken cancellationToken)
        {
            User? byEmail = await _dbContext.Users
                .FirstOrDefaultAsync(x => x.Email.ToLower() == login, cancellationToken);

            if (byEmail is not null)
            {
                return byEmail;
            }

            User? byNickname = await _dbContext.Users
                .FirstOrDefaultAsync(x => x.Nickname.ToLower() == login, cancellationToken);

            if (byNickname is not null)
            {
                return byNickname;
            }

            return await _dbContext.Users
                .Where(x => x.FullName.ToLower() == login)
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        private static string FingerprintForLog(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "empty";
            }

            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim().ToLowerInvariant()));
            return Convert.ToHexString(bytes)[..12].ToLowerInvariant();
        }
    }
}
