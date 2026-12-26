using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TooGoodToGo.Identity.Configuration;
using TooGoodToGo.Identity.Sms;

namespace TooGoodToGo.Identity.Tests;

/// <summary>Wiring of the SMS provider, mainly that the mock never reaches Production.</summary>
public sealed class SmsProviderTests
{
    private static ServiceProvider Build(string environment, params (string Key, string Value)[] settings)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Otp:Secret"] = "test-otp-secret-0123456789",
                ["Jwt:Secret"] = "test-jwt-secret-that-is-long-enough-0123",
            })
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value))
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIdentityModule(config, new Env(environment));
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Mock_sends_nothing_and_fixes_the_code()
    {
        using var sp = Build(Environments.Staging, ("Sms:Provider", "Mock"));
        using var scope = sp.CreateScope();

        Assert.IsType<MockSmsSender>(scope.ServiceProvider.GetRequiredService<ISmsSender>());
        Assert.Equal("123456", sp.GetRequiredService<IOptions<OtpOptions>>().Value.FixedCode);
    }

    [Fact]
    public void Mock_code_can_be_changed()
    {
        using var sp = Build(Environments.Staging, ("Sms:Provider", "Mock"), ("Sms:MockCode", "000111"));
        Assert.Equal("000111", sp.GetRequiredService<IOptions<OtpOptions>>().Value.FixedCode);
    }

    [Fact]
    public void Mock_code_of_the_wrong_length_is_rejected()
    {
        using var sp = Build(Environments.Staging, ("Sms:Provider", "Mock"), ("Sms:MockCode", "1111"));
        Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<OtpOptions>>().Value);
    }

    [Fact]
    public void Console_provider_keeps_random_codes()
    {
        using var sp = Build(Environments.Development, ("Sms:Provider", "Console"));
        using var scope = sp.CreateScope();

        Assert.IsType<ConsoleSmsSender>(scope.ServiceProvider.GetRequiredService<ISmsSender>());
        Assert.Null(sp.GetRequiredService<IOptions<OtpOptions>>().Value.FixedCode);
    }

    [Theory]
    [InlineData("Development", typeof(MockSmsSender))]
    [InlineData("Staging", typeof(MockSmsSender))]
    [InlineData("Production", typeof(ConsoleSmsSender))]
    [InlineData("Other", typeof(ConsoleSmsSender))]
    public void Empty_provider_follows_the_environment(string environment, Type expected)
    {
        using var sp = Build(environment, ("Sms:Provider", ""));
        using var scope = sp.CreateScope();

        Assert.IsType(expected, scope.ServiceProvider.GetRequiredService<ISmsSender>());
    }

    [Theory]
    [InlineData("Sms:Provider", "Mock")]
    [InlineData("Otp:FixedCode", "123456")]
    public void Fixed_codes_are_refused_in_production(string key, string value)
    {
        var e = Assert.Throws<InvalidOperationException>(() => Build(Environments.Production, (key, value)));
        Assert.Contains("Production", e.Message);
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
