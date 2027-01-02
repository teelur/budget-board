using System.Net;
using System.Net.Sockets;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Resources;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests.Helpers;

[Collection("IntegrationTests")]
public class AddressFilteredConnectorTests
{
    [Fact]
    public async Task ConnectAsync_WhenTheAddressIsAllowed_Connects()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = RespondOnceAsync(listener);
        using var client = CreateClient((_, _) => true);

        var response = await client.GetStringAsync(Url(listener));

        response.Should().Be("ok");
        await server;
    }

    [Fact]
    public async Task ConnectAsync_WhenTheConnectionFails_ReportsTheSocketError()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var url = Url(listener);
        listener.Stop();
        using var client = CreateClient((_, _) => true);

        var get = () => client.GetStringAsync(url);

        (await get.Should().ThrowAsync<HttpRequestException>())
            .Which.GetBaseException()
            .Should()
            .BeOfType<SocketException>();
    }

    [Fact]
    public async Task ConnectAsync_WhenNoAddressIsAllowed_Rejects()
    {
        using var client = CreateClient((_, _) => false);

        var get = () => client.GetStringAsync("http://127.0.0.1:1/");

        (await get.Should().ThrowAsync<HttpRequestException>())
            .Which.Message.Should()
            .StartWith("NoAllowedAddressError");
    }

    private static HttpClient CreateClient(Func<string, IPAddress, bool> isAllowed) =>
        new(
            new SocketsHttpHandler
            {
                UseProxy = false,
                ConnectCallback = (context, token) =>
                    AddressFilteredConnector.ConnectAsync(
                        context,
                        isAllowed,
                        TestHelper.CreateMockLocalizer<ResponseStrings>(),
                        token
                    ),
            }
        );

    private static string Url(TcpListener listener) =>
        $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";

    private static async Task RespondOnceAsync(TcpListener listener)
    {
        using var connection = await listener.AcceptTcpClientAsync();
        var stream = connection.GetStream();
        await stream.ReadAtLeastAsync(new byte[1024], 1);
        await stream.WriteAsync(
            "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nok"u8.ToArray()
        );
    }
}
