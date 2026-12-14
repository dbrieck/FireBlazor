using FireBlazor.Testing;

namespace FireBlazor.Tests.Testing;

/// <summary>
/// Tests for FakeFirestore aggregate query support.
/// </summary>
public class FakeFirestoreAggregateTests
{
    private readonly FakeFirestore _firestore = new();

    public class Order
    {
        public string? Id { get; set; }
        public decimal Amount { get; set; }
        public string? Status { get; set; }
    }

    [Fact]
    public async Task CountAsync_ReturnsDocumentCount()
    {
        // Arrange
        _firestore.SeedData("orders", new[]
        {
            new Order { Id = "1", Amount = 100 },
            new Order { Id = "2", Amount = 200 },
            new Order { Id = "3", Amount = 300 }
        });

        // Act
        var result = await _firestore.Collection<Order>("orders").Aggregate().CountAsync();

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value);
    }

    [Fact]
    public async Task SumAsync_ReturnsSumOfField()
    {
        // Arrange
        _firestore.SeedData("orders", new[]
        {
            new Order { Id = "1", Amount = 100 },
            new Order { Id = "2", Amount = 200 },
            new Order { Id = "3", Amount = 300 }
        });

        // Act
        var result = await _firestore.Collection<Order>("orders").Aggregate().SumAsync(nameof(Order.Amount));

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(600, result.Value);
    }

    [Fact]
    public async Task AverageAsync_ReturnsAverageOfField()
    {
        // Arrange
        _firestore.SeedData("orders", new[]
        {
            new Order { Id = "1", Amount = 100 },
            new Order { Id = "2", Amount = 200 },
            new Order { Id = "3", Amount = 300 }
        });

        // Act
        var result = await _firestore.Collection<Order>("orders").Aggregate().AverageAsync(nameof(Order.Amount));

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(200, result.Value);
    }

    [Fact]
    public async Task AverageAsync_WithEmptyCollection_ReturnsNull()
    {
        // Act
        var result = await _firestore.Collection<Order>("orders").Aggregate().AverageAsync(nameof(Order.Amount));

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task CountAsync_WithSimulatedError_ReturnsFailure()
    {
        // Arrange
        _firestore.SimulateError(new FirebaseError("test-code", "Test error"));

        // Act
        var result = await _firestore.Collection<Order>("orders").Aggregate().CountAsync();

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Equal("test-code", result.Error!.Code);
    }

    [Fact]
    public async Task CountAsync_WithEmptyCollection_ReturnsZero()
    {
        // Act
        var result = await _firestore.Collection<Order>("orders").Aggregate().CountAsync();

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
    }

    [Fact]
    public async Task SumAsync_WithEmptyCollection_ReturnsZero()
    {
        // Act
        var result = await _firestore.Collection<Order>("orders").Aggregate().SumAsync(nameof(Order.Amount));

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
    }

    // Firestore aggregates the whole query, so the fake must too: an aggregate after Where/Take
    // counts exactly the documents GetAsync returns for the same query.

    private void SeedMixedOrders()
    {
        _firestore.SeedData("orders", new[]
        {
            new Order { Id = "1", Amount = 100, Status = "open" },
            new Order { Id = "2", Amount = 200, Status = "paid" },
            new Order { Id = "3", Amount = 300, Status = "open" },
            new Order { Id = "4", Amount = 400, Status = "open" }
        });
    }

    [Fact]
    public async Task CountAsync_HonorsWhere()
    {
        SeedMixedOrders();

        var result = await _firestore.Collection<Order>("orders").Where(o => o.Status == "open").Aggregate().CountAsync();

        Assert.Equal(3, result.Value);
    }

    [Fact]
    public async Task SumAndAverage_HonorWhere()
    {
        SeedMixedOrders();
        var open = _firestore.Collection<Order>("orders").Where(o => o.Status == "open");

        Assert.Equal(800, (await open.Aggregate().SumAsync(nameof(Order.Amount))).Value);
        Assert.Equal(800d / 3, (await open.Aggregate().AverageAsync(nameof(Order.Amount))).Value!.Value, 6);
    }

    [Fact]
    public async Task Aggregates_HonorOrderAndLimit()
    {
        SeedMixedOrders();
        var topTwo = _firestore.Collection<Order>("orders").OrderByDescending(o => o.Amount).Take(2);

        Assert.Equal(2, (await topTwo.Aggregate().CountAsync()).Value);
        Assert.Equal(700, (await topTwo.Aggregate().SumAsync(nameof(Order.Amount))).Value);
    }

    [Fact]
    public async Task Aggregates_HonorCursors()
    {
        SeedMixedOrders();
        var middle = _firestore.Collection<Order>("orders").OrderBy(o => o.Amount).StartAfter(100m).EndBefore(400m);

        Assert.Equal(2, (await middle.Aggregate().CountAsync()).Value);
        Assert.Equal(500, (await middle.Aggregate().SumAsync(nameof(Order.Amount))).Value);
    }

    [Fact]
    public async Task AverageAsync_WhereMatchesNothing_ReturnsNull()
    {
        SeedMixedOrders();

        var result = await _firestore.Collection<Order>("orders").Where(o => o.Status == "void").Aggregate().AverageAsync(nameof(Order.Amount));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }
}
