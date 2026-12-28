namespace Fulfillment.UnitTests;

using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Fulfillment.Application.Interfaces.Shipping;
using Fulfillment.Application.Contracts.Shipping;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.Carriers.Ghn;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

public class GhnGatewayFeeFallbackTests
{
    private static CarrierFeeCalculationRequest CreateRequest(int weight = 500) =>
        new(
            FromAddress: new ShippingAddress("Sender", "0901234567", "123 Sender", "20804", DistrictId: 1442),
            ToAddress: new ShippingAddress("Receiver", "0909876543", "456 Receiver", "20805", DistrictId: 1450),
            TotalWeightInGrams: weight
        );

    private sealed class DelegatingHandlerStub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handlerFunc)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handlerFunc(request, cancellationToken);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Checkout_quote_rejects_the_legacy_ward_from_preview_or_fee(bool previewRejects)
    {
        const string rejection = """
            {"code":400,"message":"Tài khoản không sử dụng được mã phường/xã cũ (to_ward_code=180402).","code_message":"USER_ERR_COMMON"}
            """;
        var baseUrl = new Uri("https://dev-online-gateway.ghn.vn");
        var options = Options.Create(new GhnOptions { Token = "test", BaseUrl = baseUrl.ToString(), ShopId = "12" });
        var attempts = 0;
        using var http = new HttpClient(new DelegatingHandlerStub(async (message, ct) =>
        {
            attempts++;
            var isPreview = attempts == 1;
            message.RequestUri!.AbsolutePath.Should().EndWith(isPreview ? "/preview" : "/fee");
            using var payload = JsonDocument.Parse(await message.Content!.ReadAsStringAsync(ct));
            payload.RootElement.GetProperty("to_ward_code").GetString().Should().Be("180402");
            if (isPreview)
            {
                message.Headers.GetValues("ShopId").Should().ContainSingle().Which.Should().Be("42");
                payload.RootElement.GetProperty("to_phone").GetString().Should().NotBe("0909876543");
            }
            return isPreview && !previewRejects
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(rejection) };
        })) { BaseAddress = baseUrl };
        var gateway = new GhnGateway(options, NullLogger<GhnGateway>.Instance, http);
        var request = CreateRequest();
        request = request with { ValidateDestination = true, ShopId = 42, ToAddress = request.ToAddress with { WardCode = "180402" } };

        var error = await Assert.ThrowsAsync<Fulfillment.Application.Exceptions.CarrierIntegrationException>(() => gateway.CalculateFeeAsync(request));
        error.ErrorCode.Should().Be("SHIPPING_DESTINATION_UNSUPPORTED");
        attempts.Should().Be(previewRejects ? 1 : 2);
    }

    [Fact]
    public async Task Checkout_quote_keeps_the_fee_fallback_when_preview_and_fee_are_unavailable()
    {
        var options = Options.Create(new GhnOptions { Token = "test", BaseUrl = "https://dev-online-gateway.ghn.vn" });
        var attempts = 0;
        using var http = new HttpClient(new DelegatingHandlerStub((_, _) =>
        {
            attempts++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }));
        var gateway = new GhnGateway(options, NullLogger<GhnGateway>.Instance, http);

        var result = await gateway.CalculateFeeAsync(CreateRequest() with { ValidateDestination = true });

        result.TotalFee.Should().Be(31000m);
        attempts.Should().Be(2);
    }

    [Fact]
    public async Task CalculateFeeAsync_WhenTokenIsMissing_ReturnsDefault31kFallback()
    {
        var options = Options.Create(new GhnOptions
        {
            Token = "",
            BaseUrl = "https://dev-online-gateway.ghn.vn"
        });
        var httpClient = new HttpClient(new DelegatingHandlerStub((_, _) =>
            throw new InvalidOperationException("Should not be called")))
        {
            BaseAddress = new Uri(options.Value.BaseUrl)
        };
        var gateway = new GhnGateway(options, NullLogger<GhnGateway>.Instance, httpClient);

        var result = await gateway.CalculateFeeAsync(CreateRequest());

        result.TotalFee.Should().Be(31000.00m);
        result.ServiceCode.Should().Be("GHN_DEFAULT");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "Internal server error")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Service unavailable")]
    [InlineData(HttpStatusCode.Unauthorized, "Unauthorized")]
    [InlineData(HttpStatusCode.BadRequest, "Bad request")]
    public async Task CalculateFeeAsync_WhenGhnReturnsHttpError_ReturnsDefault31kFallback(HttpStatusCode statusCode, string content)
    {
        var options = Options.Create(new GhnOptions
        {
            Token = "test-token",
            ShopId = "123",
            BaseUrl = "https://dev-online-gateway.ghn.vn"
        });
        var httpClient = new HttpClient(new DelegatingHandlerStub((_, _) =>
            Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(content)
            })))
        {
            BaseAddress = new Uri(options.Value.BaseUrl)
        };
        var gateway = new GhnGateway(options, NullLogger<GhnGateway>.Instance, httpClient);

        var result = await gateway.CalculateFeeAsync(CreateRequest());

        result.TotalFee.Should().Be(31000.00m);
        result.ServiceCode.Should().Be("GHN_DEFAULT");
    }

    [Fact]
    public async Task CalculateFeeAsync_WhenGhnReturnsNon200CodeInBody_ReturnsDefault31kFallback()
    {
        var options = Options.Create(new GhnOptions
        {
            Token = "test-token",
            ShopId = "123",
            BaseUrl = "https://dev-online-gateway.ghn.vn"
        });
        var responseBody = JsonSerializer.Serialize(new
        {
            code = 400,
            message = "to ward not found",
            data = (object?)null
        });
        var httpClient = new HttpClient(new DelegatingHandlerStub((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, System.Text.Encoding.UTF8, "application/json")
            })))
        {
            BaseAddress = new Uri(options.Value.BaseUrl)
        };
        var gateway = new GhnGateway(options, NullLogger<GhnGateway>.Instance, httpClient);

        var result = await gateway.CalculateFeeAsync(CreateRequest());

        result.TotalFee.Should().Be(31000.00m);
        result.ServiceCode.Should().Be("GHN_DEFAULT");
    }

    [Fact]
    public async Task CalculateFeeAsync_WhenNetworkFails_ReturnsDefault31kFallback()
    {
        var options = Options.Create(new GhnOptions
        {
            Token = "test-token",
            ShopId = "123",
            BaseUrl = "https://dev-online-gateway.ghn.vn"
        });
        var httpClient = new HttpClient(new DelegatingHandlerStub((_, _) =>
            throw new HttpRequestException("Connection refused")))
        {
            BaseAddress = new Uri(options.Value.BaseUrl)
        };
        var gateway = new GhnGateway(options, NullLogger<GhnGateway>.Instance, httpClient);

        var result = await gateway.CalculateFeeAsync(CreateRequest());

        result.TotalFee.Should().Be(31000.00m);
        result.ServiceCode.Should().Be("GHN_DEFAULT");
    }

    [Fact]
    public async Task CalculateFeeAsync_WhenGhnSucceeds_ReturnsActualCalculatedFee()
    {
        var options = Options.Create(new GhnOptions
        {
            Token = "test-token",
            ShopId = "123",
            BaseUrl = "https://dev-online-gateway.ghn.vn"
        });
        var responseBody = JsonSerializer.Serialize(new
        {
            code = 200,
            message = "Success",
            data = new
            {
                total = 20900m,
                service_fee = 20900m
            }
        });
        var httpClient = new HttpClient(new DelegatingHandlerStub((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, System.Text.Encoding.UTF8, "application/json")
            })))
        {
            BaseAddress = new Uri(options.Value.BaseUrl)
        };
        var gateway = new GhnGateway(options, NullLogger<GhnGateway>.Instance, httpClient);

        var result = await gateway.CalculateFeeAsync(CreateRequest());

        result.TotalFee.Should().Be(20900m);
        result.ServiceCode.Should().Be("GHN_STANDARD");
    }
}
