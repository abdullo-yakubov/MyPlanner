using Microsoft.Extensions.Logging.Abstractions;
using MyPlanner.Application.Abstractions;
using MyPlanner.Application.Services;
using MyPlanner.Domain.Security;
using Xunit;

namespace MyPlanner.UnitTests.Foundation;

public sealed class SecurityRulesTests
{
    [Theory]
    [InlineData("2580", true)]
    [InlineData("12345678", true)]
    [InlineData("", false)]
    [InlineData("123", false)]
    [InlineData("123456789", false)]
    [InlineData("12a4", false)]
    [InlineData("7777", false)]
    public void PinPolicy_accepts_only_non_trivial_pins_of_four_to_eight_digits(string pin, bool expected)
    {
        Assert.Equal(expected, PinPolicy.Validate(pin).IsSuccess);
    }

    [Theory]
    [InlineData(299, false)]
    [InlineData(300, true)]
    [InlineData(-1, true)]
    public void AutoLockPolicy_locks_after_the_timeout_or_when_the_clock_goes_back(int elapsedSeconds, bool expected)
    {
        var backgroundedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        var locked = AutoLockPolicy.IsLockRequired(backgroundedAt, backgroundedAt.AddSeconds(elapsedSeconds), 5);

        Assert.Equal(expected, locked);
    }

    [Fact]
    public async Task Five_wrong_pins_block_even_the_correct_one_until_the_lockout_expires()
    {
        var clock = new ManualClock();
        var service = new PinService(new MemorySecureStorage(), new PlainHasher(), clock, NullLogger<PinService>.Instance);
        await service.SetPinAsync("2580", CancellationToken.None);

        for (var attempt = 0; attempt < PinService.MaxFailedAttempts; attempt++)
        {
            var wrong = await service.VerifyAsync("1111", CancellationToken.None);
            Assert.False(wrong.Value);
        }

        var blocked = await service.VerifyAsync("2580", CancellationToken.None);
        Assert.Equal("pin.locked", blocked.Error.Code);

        clock.Now += PinService.LockoutDuration;
        var afterLockout = await service.VerifyAsync("2580", CancellationToken.None);
        Assert.True(afterLockout.Value);
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MemorySecureStorage : ISecureStorage
    {
        private readonly Dictionary<string, string> _values = [];

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(_values.GetValueOrDefault(key));

        public Task SetAsync(string key, string value, CancellationToken cancellationToken)
        {
            _values[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken)
        {
            _values.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class PlainHasher : IPinHasher
    {
        public string Hash(string pin) => "test:" + pin;

        public bool Verify(string pin, string storedHash) => storedHash == Hash(pin);
    }
}
