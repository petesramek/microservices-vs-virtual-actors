namespace Microservices.Tests;

using Microservices.Tests.Infrastructure;
using Shouldly;
using System.Net.Http.Json;
using Workbench.Contracts.Inventory;
using Workbench.Contracts.Orders;
using Workbench.Contracts.Scenarios;
using Xunit;

/// <summary>
/// Tests for the microservice-style order workflow through Orders.Api.
/// </summary>
public sealed class OrdersApiWorkflowTests
{
    [Fact]
    public async Task OrdersApiCompletesSuccessfulOrder()
    {
        await using var factory = new OrdersApiFactory();
        using HttpClient client = factory.CreateClient();
        Guid runId = Guid.NewGuid();
        var request = new RunScenarioRequest
        {
            RunId = runId,
            ProductId = "product-001",
            Quantity = 2,
        };
        await InitializeInventoryAsync(factory, runId, request.ProductId, 10);

        OrderResponse response = await PlaceOrderAsync(client, request);
        InventoryResponse inventory = await factory.InventoryClient.GetAsync(
            runId,
            request.ProductId,
            CancellationToken.None);

        response.Status.ShouldBe(OrderStatus.Completed);
        inventory.AvailableQuantity.ShouldBe(8);
    }

    [Fact]
    public async Task OrdersApiRejectsOrderWhenInventoryIsInsufficient()
    {
        await using var factory = new OrdersApiFactory();
        using HttpClient client = factory.CreateClient();
        Guid runId = Guid.NewGuid();
        var request = new RunScenarioRequest
        {
            RunId = runId,
            ProductId = "product-001",
            Quantity = 2,
        };
        await InitializeInventoryAsync(factory, runId, request.ProductId, 1);

        OrderResponse response = await PlaceOrderAsync(client, request);
        InventoryResponse inventory = await factory.InventoryClient.GetAsync(
            runId,
            request.ProductId,
            CancellationToken.None);

        response.Status.ShouldBe(OrderStatus.Rejected);
        response.Reason.ShouldBe("InsufficientInventory");
        inventory.AvailableQuantity.ShouldBe(1);
    }

    [Fact]
    public async Task OrdersApiReleasesInventoryWhenPaymentFails()
    {
        await using var factory = new OrdersApiFactory();
        using HttpClient client = factory.CreateClient();
        Guid runId = Guid.NewGuid();
        var request = new RunScenarioRequest
        {
            RunId = runId,
            ProductId = "product-001",
            Quantity = 2,
            SimulatePaymentFailure = true,
        };
        await InitializeInventoryAsync(factory, runId, request.ProductId, 10);

        OrderResponse response = await PlaceOrderAsync(client, request);
        InventoryResponse inventory = await factory.InventoryClient.GetAsync(
            runId,
            request.ProductId,
            CancellationToken.None);

        response.Status.ShouldBe(OrderStatus.Rejected);
        response.Reason.ShouldBe("PaymentFailed");
        inventory.AvailableQuantity.ShouldBe(10);
    }

    [Fact]
    public async Task OrdersApiDoesNotOverReserveInventoryForConcurrentOrders()
    {
        await using var factory = new OrdersApiFactory();
        using HttpClient client = factory.CreateClient();
        Guid runId = Guid.NewGuid();
        await InitializeInventoryAsync(factory, runId, "product-001", 3);

        Task<OrderResponse>[] tasks = Enumerable.Range(1, 10)
            .Select(index => PlaceOrderAsync(client, new RunScenarioRequest
            {
                RunId = runId,
                OrderId = Guid.NewGuid(),
                ProductId = "product-001",
                Quantity = 1,
                IdempotencyKey = $"concurrent-{index}",
            }))
            .ToArray();

        OrderResponse[] results = await Task.WhenAll(tasks);
        InventoryResponse inventory = await factory.InventoryClient.GetAsync(
            runId,
            "product-001",
            CancellationToken.None);

        results.Count(result => result.Status == OrderStatus.Completed).ShouldBe(3);
        results.Count(result => result.Status == OrderStatus.Rejected).ShouldBe(7);
        inventory.AvailableQuantity.ShouldBe(0);
    }

    [Fact]
    public async Task OrdersApiReturnsExistingOrderForDuplicateIdempotencyKey()
    {
        await using var factory = new OrdersApiFactory();
        using HttpClient client = factory.CreateClient();
        Guid runId = Guid.NewGuid();
        var request = new RunScenarioRequest
        {
            RunId = runId,
            OrderId = Guid.NewGuid(),
            ProductId = "product-001",
            Quantity = 2,
            IdempotencyKey = "duplicate-request",
        };
        await InitializeInventoryAsync(factory, runId, request.ProductId, 10);

        OrderResponse first = await PlaceOrderAsync(client, request);
        OrderResponse second = await PlaceOrderAsync(client, request);
        InventoryResponse inventory = await factory.InventoryClient.GetAsync(
            runId,
            request.ProductId,
            CancellationToken.None);

        first.ShouldBe(second);
        inventory.AvailableQuantity.ShouldBe(8);
    }

    [Fact]
    public async Task SameIdempotencyKeyIsIndependentAcrossCustomersWithinOneRun()
    {
        await using var factory = new OrdersApiFactory();
        using HttpClient client = factory.CreateClient();
        Guid runId = Guid.NewGuid();
        await InitializeInventoryAsync(factory, runId, "product-001", 10);

        OrderResponse[] results = await Task.WhenAll(
            PlaceOrderAsync(client, new RunScenarioRequest
            {
                RunId = runId,
                CustomerId = "customer-001",
                ProductId = "product-001",
                Quantity = 2,
                IdempotencyKey = "shared-key",
            }),
            PlaceOrderAsync(client, new RunScenarioRequest
            {
                RunId = runId,
                CustomerId = "customer-002",
                ProductId = "product-001",
                Quantity = 2,
                IdempotencyKey = "shared-key",
            }));

        InventoryResponse inventory = await factory.InventoryClient.GetAsync(
            runId,
            "product-001",
            CancellationToken.None);

        results.Count(result => result.Status == OrderStatus.Completed).ShouldBe(2);
        inventory.AvailableQuantity.ShouldBe(6);
    }

    [Fact]
    public async Task ConcurrentRunsKeepInventoryIndependentForTheSameProduct()
    {
        await using var factory = new OrdersApiFactory();
        using HttpClient client = factory.CreateClient();
        Guid firstRunId = Guid.NewGuid();
        Guid secondRunId = Guid.NewGuid();
        await InitializeInventoryAsync(factory, firstRunId, "product-001", 1);
        await InitializeInventoryAsync(factory, secondRunId, "product-001", 10);

        OrderResponse[] results = await Task.WhenAll(
            PlaceOrderAsync(client, new RunScenarioRequest
            {
                RunId = firstRunId,
                ProductId = "product-001",
                Quantity = 2,
            }),
            PlaceOrderAsync(client, new RunScenarioRequest
            {
                RunId = secondRunId,
                ProductId = "product-001",
                Quantity = 2,
            }));

        InventoryResponse firstInventory = await factory.InventoryClient.GetAsync(
            firstRunId,
            "product-001",
            CancellationToken.None);
        InventoryResponse secondInventory = await factory.InventoryClient.GetAsync(
            secondRunId,
            "product-001",
            CancellationToken.None);

        results[0].Status.ShouldBe(OrderStatus.Rejected);
        results[1].Status.ShouldBe(OrderStatus.Completed);
        firstInventory.AvailableQuantity.ShouldBe(1);
        secondInventory.AvailableQuantity.ShouldBe(8);
    }

    private static Task<InventoryResponse> InitializeInventoryAsync(
        OrdersApiFactory factory,
        Guid runId,
        string productId,
        int quantity)
    {
        return factory.InventoryClient.InitializeAsync(
            new InitializeInventoryRequest(runId, productId, quantity),
            CancellationToken.None);
    }

    private static async Task<OrderResponse> PlaceOrderAsync(HttpClient client, RunScenarioRequest request)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync($"/api/orders", request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OrderResponse>().ConfigureAwait(false))!;
    }
}


