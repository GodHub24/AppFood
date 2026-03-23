using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ServerFood.Data;
using ServerFood.Models;
using ServerFood.Options;

namespace ServerFood.Services
{
    public readonly record struct LockoutStatus(bool IsLockedOut, DateTime? LockedUntilUtc, int RemainingAttempts);

    public interface IUserSecurityService
    {
        Task<LockoutStatus> GetLockoutStatusAsync(int userId, CancellationToken cancellationToken);
        Task RegisterFailedLoginAsync(int userId, CancellationToken cancellationToken);
        Task RegisterSuccessfulLoginAsync(int userId, CancellationToken cancellationToken);
    }

    public sealed class UserSecurityService : IUserSecurityService
    {
        private readonly AppDbContext _dbContext;
        private readonly AuthOptions _authOptions;

        public UserSecurityService(AppDbContext dbContext, IOptions<AuthOptions> authOptions)
        {
            _dbContext = dbContext;
            _authOptions = authOptions.Value;
        }

        public async Task<LockoutStatus> GetLockoutStatusAsync(int userId, CancellationToken cancellationToken)
        {
            UserSecurityState state = await GetOrCreateStateAsync(userId, cancellationToken);
            DateTime now = DateTime.UtcNow;

            if (state.LockoutEndUtc.HasValue && state.LockoutEndUtc.Value > now)
            {
                return new LockoutStatus(
                    IsLockedOut: true,
                    LockedUntilUtc: state.LockoutEndUtc,
                    RemainingAttempts: 0);
            }

            if (state.LockoutEndUtc.HasValue && state.LockoutEndUtc.Value <= now)
            {
                state.LockoutEndUtc = null;
                state.FailedLoginAttempts = 0;
                await _dbContext.SaveChangesAsync(cancellationToken);
            }

            int remaining = Math.Max(0, _authOptions.MaxFailedLoginAttempts - state.FailedLoginAttempts);
            return new LockoutStatus(false, null, remaining);
        }

        public async Task RegisterFailedLoginAsync(int userId, CancellationToken cancellationToken)
        {
            UserSecurityState state = await GetOrCreateStateAsync(userId, cancellationToken);
            DateTime now = DateTime.UtcNow;

            if (state.LockoutEndUtc.HasValue && state.LockoutEndUtc.Value > now)
            {
                return;
            }

            state.FailedLoginAttempts += 1;
            state.LastFailedAtUtc = now;

            if (state.FailedLoginAttempts >= _authOptions.MaxFailedLoginAttempts)
            {
                state.LockoutEndUtc = now.AddMinutes(_authOptions.LockoutMinutes);
                state.FailedLoginAttempts = 0;
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        public async Task RegisterSuccessfulLoginAsync(int userId, CancellationToken cancellationToken)
        {
            UserSecurityState state = await GetOrCreateStateAsync(userId, cancellationToken);
            state.FailedLoginAttempts = 0;
            state.LockoutEndUtc = null;
            state.LastSuccessfulLoginAtUtc = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        private async Task<UserSecurityState> GetOrCreateStateAsync(int userId, CancellationToken cancellationToken)
        {
            UserSecurityState? state = await _dbContext.UserSecurityStates
                .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);

            if (state is not null)
            {
                return state;
            }

            state = new UserSecurityState
            {
                UserId = userId,
                FailedLoginAttempts = 0
            };

            _dbContext.UserSecurityStates.Add(state);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return state;
        }
    }
}
