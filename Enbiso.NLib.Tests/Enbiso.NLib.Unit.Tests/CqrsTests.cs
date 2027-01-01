using Enbiso.NLib.Cqrs;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Enbiso.NLib.Unit.Tests;

public class CqrsTests
{
    [Fact]
    public async Task Behaviors_wrap_the_handler_in_registration_order()
    {
        var log = new List<string>();
        var services = Services(log);
        services.AddTransient(typeof(ICommandBehavior<,>), typeof(Outer<,>));
        services.AddTransient<ICommandBehavior<Greet, Greeting>, Inner>();
        services.AddTransient<ICommandPreProcessor<Greet, Greeting>, Processors>();
        services.AddTransient<ICommandPostProcessor<Greet, Greeting>, Processors>();
        services.AddCqrs(typeof(CqrsTests).Assembly);

        var response = await Bus(services).Send(new Greet("Ada"));

        Assert.Equal("Hello Ada", response.Text);
        Assert.Equal(["outer", "inner", "pre", "handler", "post", "inner end", "outer end"], log);
    }

    [Fact]
    public async Task Invalid_commands_do_not_reach_the_handler()
    {
        var log = new List<string>();
        var services = Services(log);
        services.AddTransient<ICommandValidator<Greet>, Validator>();
        services.AddCqrs(typeof(CqrsTests).Assembly);

        await Assert.ThrowsAsync<CommandValidationException>(() => Bus(services).Send(new Greet("")));

        Assert.Empty(log);
    }

    [Fact]
    public async Task Adding_an_assembly_later_registers_its_handlers_once()
    {
        var log = new List<string>();
        var services = Services(log);
        services.AddCqrs(typeof(string).Assembly);
        services.AddCqrs(typeof(CqrsTests).Assembly);
        services.AddCqrs(typeof(CqrsTests).Assembly);

        await Bus(services).Send(new Greet("Ada"));

        Assert.Equal(["handler"], log);
        Assert.Single(services, s => s.ServiceType == typeof(ICommandBus));
        Assert.Equal(3, services.Count(s => s.ServiceType == typeof(ICommandBehavior<,>)));
    }

    private static IServiceCollection Services(List<string> log) =>
        new ServiceCollection().AddLogging().AddSingleton(log);

    private static ICommandBus Bus(IServiceCollection services) =>
        services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ICommandBus>();

    public record Greeting(string Text) : ICommandResponse;

    public record Greet(string Name) : ICommand<Greeting>;

    public class GreetHandler(List<string> log) : ICommandHandler<Greet, Greeting>
    {
        public Task<Greeting> Handle(Greet command, CancellationToken cancellationToken)
        {
            log.Add("handler");
            return Task.FromResult(new Greeting($"Hello {command.Name}"));
        }
    }

    private class Outer<TCommand, TResponse>(List<string> log) : ICommandBehavior<TCommand, TResponse>
        where TCommand : ICommand<TResponse> where TResponse : ICommandResponse
    {
        public async Task<TResponse> Handle(TCommand request, CommandHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
        {
            log.Add("outer");
            var response = await next();
            log.Add("outer end");
            return response;
        }
    }

    private class Inner(List<string> log) : ICommandBehavior<Greet, Greeting>
    {
        public async Task<Greeting> Handle(Greet request, CommandHandlerDelegate<Greeting> next, CancellationToken cancellationToken)
        {
            log.Add("inner");
            var response = await next();
            log.Add("inner end");
            return response;
        }
    }

    private class Processors(List<string> log) : ICommandPreProcessor<Greet, Greeting>, ICommandPostProcessor<Greet, Greeting>
    {
        public Task Process(Greet request, CancellationToken cancellationToken)
        {
            log.Add("pre");
            return Task.CompletedTask;
        }

        public Task Process(Greet request, Greeting response, CancellationToken cancellationToken)
        {
            log.Add("post");
            return Task.CompletedTask;
        }
    }

    private class Validator : ICommandValidator<Greet>
    {
        public Task<IEnumerable<ValidationError>> Validate(Greet command) =>
            Task.FromResult<IEnumerable<ValidationError>>(command.Name == "" ? [new ValidationError("Name", "required")] : []);
    }
}
