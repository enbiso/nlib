using Enbiso.NLib.Cqrs;
using Enbiso.NLib.Cqrs.Idempotent;
using Enbiso.NLib.Idempotency;
using Enbiso.NLib.Idempotency.EntityFramework;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Enbiso.NLib.Unit.Tests;

public sealed class IdempotencyTests : IDisposable
{
    private readonly string _file = Path.GetTempFileName();
    private readonly Payments _payments = new();
    private readonly string _requestId = Guid.NewGuid().ToString();
    private readonly ServiceProvider _provider;

    public IdempotencyTests()
    {
        var services = new ServiceCollection().AddLogging().AddSingleton(_payments);
        services.AddDbContext<Db>(o => o.UseSqlite($"Data Source={_file};Pooling=False"));
        services.AddIdempotency<Db>();
        services.AddCqrsIdempotent(typeof(IdempotencyTests).Assembly);
        _provider = services.BuildServiceProvider();
        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        File.Delete(_file);
    }

    [Fact]
    public async Task A_repeated_request_returns_the_first_response()
    {
        var first = await Send();
        var second = await Send();

        Assert.Equal(first, second);
        Assert.Equal(1, _payments.Count);
    }

    [Fact]
    public async Task An_overlapping_request_does_not_run_the_command_again()
    {
        _payments.Gate = new TaskCompletionSource();
        var first = Send();
        await _payments.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<RequestInProgressException>(Send);
        _payments.Gate.SetResult();

        Assert.Equal(await first, await Send());
        Assert.Equal(1, _payments.Count);
    }

    [Fact]
    public async Task A_failed_request_can_be_sent_again_and_its_changes_are_not_saved()
    {
        _payments.Fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(Send);
        _payments.Fail = false;

        await Send();

        using var scope = _provider.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<Db>().Set<Payment>()
            .CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_crashed_request_can_be_sent_again_after_the_timeout()
    {
        using (var scope = _provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IRequestLogRepo>().TryAddAsync(new RequestLog
            {
                Id = Guid.Parse(_requestId), Name = "Pay", Time = DateTime.UtcNow.AddMinutes(-11)
            });

        await Send();

        Assert.Equal(1, _payments.Count);
    }

    private async Task<Paid> Send()
    {
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IIdempotentCommandBus>().Send(new Pay(), _requestId);
    }

    public record Paid(int Number) : ICommandResponse;

    public record Pay : ICommand<Paid>;

    public class Payment
    {
        public int Id { get; set; }
    }

    public class Payments
    {
        public int Count;
        public bool Fail;
        public TaskCompletionSource Gate;
        public readonly TaskCompletionSource Started = new();
    }

    public class PayHandler(Payments payments, Db db) : ICommandHandler<Pay, Paid>
    {
        public async Task<Paid> Handle(Pay command, CancellationToken cancellationToken)
        {
            db.Add(new Payment());
            payments.Started.TrySetResult();
            if (payments.Gate != null) await payments.Gate.Task;
            if (payments.Fail) throw new InvalidOperationException();
            await db.SaveChangesAsync(cancellationToken);
            return new Paid(Interlocked.Increment(ref payments.Count));
        }
    }

    public class Db(DbContextOptions<Db> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyIdempotencyConfiguration();
            modelBuilder.Entity<Payment>();
        }
    }
}
