using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AiMeter.Services;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class MistralApiClientTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        public int Calls { get; private set; }
        public string? Authorization { get; private set; }
        public string? ApiKey { get; private set; }
        public string? Accept { get; private set; }
        public string? UserAgent { get; private set; }

        public CapturingHandler(HttpStatusCode status = HttpStatusCode.OK) => _status = status;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            Authorization = request.Headers.Authorization?.ToString();
            ApiKey = request.Headers.TryGetValues("x-api-key", out var values)
                ? string.Join(",", values)
                : null;
            Accept = request.Headers.Accept.ToString();
            UserAgent = request.Headers.UserAgent.ToString();

            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent("{}"),
            });
        }
    }

    [Fact]
    public async Task Sends_the_key_in_both_documented_headers()
    {
        var handler = new CapturingHandler();
        using var client = new MistralApiClient(handler);

        var (status, body) = await client.GetAsync(MistralApiClient.BudgetPath, "secret-key");

        status.Should().Be(200);
        body.Should().Be("{}");
        handler.Authorization.Should().Be("Bearer secret-key");
        handler.ApiKey.Should().Be("secret-key");
        handler.Accept.Should().Contain("application/json");
        handler.UserAgent.Should().StartWith("AiMeter/");
    }

    [Fact]
    public async Task Refuses_any_other_path_before_making_a_request()
    {
        var handler = new CapturingHandler();
        using var client = new MistralApiClient(handler);

        var act = () => client.GetAsync("/v1/admin/usage", "secret-key");

        await act.Should().ThrowAsync<ArgumentException>();
        handler.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Returns_a_redirect_instead_of_following_it()
    {
        var handler = new CapturingHandler(HttpStatusCode.Redirect);
        using var client = new MistralApiClient(handler);

        var (status, _) = await client.GetAsync(MistralApiClient.BudgetPath, "secret-key");

        status.Should().Be(302);
        handler.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Rejects_a_blank_key()
    {
        using var client = new MistralApiClient(new CapturingHandler());

        var act = () => client.GetAsync(MistralApiClient.BudgetPath, "  ");

        await act.Should().ThrowAsync<ArgumentException>();
    }
}
