using System;
using Moq;
using Order_Project.Models;
using Order_Project.Services;
using Order_Project.Services.Intefraces;
using Xunit;

namespace Order_Project_Tests
{
    public class OrderServiceTests
    {
        private readonly Mock<IInventoryService> _inventoryMock = new();
        private readonly Mock<IPaymentService> _paymentMock = new();
        private readonly Mock<INotificationService> _notificationMock = new();

        private OrderService CreateSut()
            => new OrderService(_inventoryMock.Object, _paymentMock.Object, _notificationMock.Object);

        [Fact]
        public void CreateOrder_ProductNull_ThrowsArgumentException()
        {
            var sut = CreateSut();

            var ex = Assert.Throws<ArgumentException>(() => sut.CreateOrder(null!, 1));
            Assert.Equal("Product name required.", ex.Message);
        }

        [Fact]
        public void CreateOrder_ProductEmpty_ThrowsArgumentException()
        {
            var sut = CreateSut();

            var ex = Assert.Throws<ArgumentException>(() => sut.CreateOrder("", 1));
            Assert.Equal("Product name required.", ex.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-100)]
        public void CreateOrder_QuantityNotPositive_ThrowsArgumentException(int quantity)
        {
            var sut = CreateSut();

            var ex = Assert.Throws<ArgumentException>(() => sut.CreateOrder("Milk", quantity));
            Assert.Equal("Quantity must be positive.", ex.Message);
        }

        [Fact]
        public void CreateOrder_NotEnoughStock_ThrowsAndDoesNotCallOtherServices()
        {
            _inventoryMock.Setup(x => x.CheckStock("Phone", 2)).Returns(false);

            var sut = CreateSut();

            var ex = Assert.Throws<InvalidOperationException>(() => sut.CreateOrder("Phone", 2));
            Assert.Equal("Not enough stock.", ex.Message);

            _inventoryMock.Verify(x => x.ReduceStock(It.IsAny<string>(), It.IsAny<int>()), Times.Never);
            _paymentMock.Verify(x => x.ProcessPayment(It.IsAny<Order>()), Times.Never);
            _notificationMock.Verify(x => x.SendConfirmation(It.IsAny<Order>()), Times.Never);
        }

        [Fact]
        public void CreateOrder_Success_CreatesOrderAndSendsConfirmation()
        {
            _inventoryMock.Setup(x => x.CheckStock("Book", 3)).Returns(true);
            _paymentMock.Setup(x => x.ProcessPayment(It.IsAny<Order>())).Returns(true);

            var sut = CreateSut();

            var order = sut.CreateOrder("Book", 3);

            Assert.NotNull(order);
            Assert.Equal(1, order.Id);
            Assert.Equal("Book", order.Product);
            Assert.Equal(3, order.Quantity);
            Assert.True(order.IsPaid);

            _inventoryMock.Verify(
                x => x.ReduceStock(It.Is<string>(p => p == "Book"), It.Is<int>(q => q == 3)),
                Times.Once);

            _paymentMock.Verify(
                x => x.ProcessPayment(It.Is<Order>(o => o.Product == "Book" && o.Quantity == 3)),
                Times.Once);

            _notificationMock.Verify(
                x => x.SendConfirmation(It.Is<Order>(o => o.IsPaid)),
                Times.Once);

            var orders = sut.GetOrders();
            Assert.NotEmpty(orders);
            Assert.Contains(orders, o => o.Id == 1);
        }

        [Fact]
        public void CreateOrder_TwoSuccessOrders_IdIncrements_AndCallsExactlyTwice()
        {
            _inventoryMock.Setup(x => x.CheckStock(It.IsAny<string>(), It.IsAny<int>())).Returns(true);
            _paymentMock.Setup(x => x.ProcessPayment(It.IsAny<Order>())).Returns(true);

            var sut = CreateSut();

            var o1 = sut.CreateOrder("A", 1);
            var o2 = sut.CreateOrder("B", 2);

            Assert.Equal(1, o1.Id);
            Assert.Equal(2, o2.Id);
            Assert.NotEqual(o1.Id, o2.Id);

            _inventoryMock.Verify(x => x.ReduceStock(It.IsAny<string>(), It.IsAny<int>()), Times.Exactly(2));
            _paymentMock.Verify(x => x.ProcessPayment(It.IsAny<Order>()), Times.Exactly(2));
            _notificationMock.Verify(x => x.SendConfirmation(It.IsAny<Order>()), Times.Exactly(2));
        }

        [Fact]
        public void CreateOrder_PaymentFailed_IncreasesStockAndThrows()
        {
            _inventoryMock.Setup(x => x.CheckStock("TV", 1)).Returns(true);
            _paymentMock.Setup(x => x.ProcessPayment(It.IsAny<Order>())).Returns(false);

            var sut = CreateSut();

            var ex = Assert.Throws<InvalidOperationException>(() => sut.CreateOrder("TV", 1));
            Assert.Equal("Payment failed.", ex.Message);

            _inventoryMock.Verify(x => x.ReduceStock("TV", 1), Times.Once);
            _inventoryMock.Verify(x => x.IncreaseStock("TV", 1), Times.Once);
            _notificationMock.Verify(x => x.SendConfirmation(It.IsAny<Order>()), Times.Never);

            Assert.Empty(sut.GetOrders());
        }

        [Fact]
        public void UpdateOrder_OrderNotFound_ReturnsFalse()
        {
            var sut = CreateSut();

            var result = sut.UpdateOrder(999, 10);

            Assert.False(result);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void UpdateOrder_InvalidNewQuantity_ReturnsFalse(int newQuantity)
        {
            _inventoryMock.Setup(x => x.CheckStock(It.IsAny<string>(), It.IsAny<int>())).Returns(true);
            _paymentMock.Setup(x => x.ProcessPayment(It.IsAny<Order>())).Returns(true);

            var sut = CreateSut();
            var order = sut.CreateOrder("Pen", 1);

            var result = sut.UpdateOrder(order.Id, newQuantity);

            Assert.False(result);
        }

        [Fact]
        public void UpdateOrder_Valid_ReturnsTrueAndUpdatesQuantity()
        {
            _inventoryMock.Setup(x => x.CheckStock(It.IsAny<string>(), It.IsAny<int>())).Returns(true);
            _paymentMock.Setup(x => x.ProcessPayment(It.IsAny<Order>())).Returns(true);

            var sut = CreateSut();
            var order = sut.CreateOrder("Pen", 2);

            var result = sut.UpdateOrder(order.Id, 7);

            Assert.True(result);

            var stored = sut.GetOrders().Find(o => o.Id == order.Id);
            Assert.NotNull(stored);
            Assert.Equal(7, stored!.Quantity);
        }

        [Fact]
        public void RemoveOrder_OrderNotFound_ReturnsFalse_AndDoesNotIncreaseStock()
        {
            var sut = CreateSut();

            var result = sut.RemoveOrder(123);

            Assert.False(result);
            _inventoryMock.Verify(x => x.IncreaseStock(It.IsAny<string>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public void RemoveOrder_ExistingOrder_RemovesAndIncreasesStock()
        {
            _inventoryMock.Setup(x => x.CheckStock(It.IsAny<string>(), It.IsAny<int>())).Returns(true);
            _paymentMock.Setup(x => x.ProcessPayment(It.IsAny<Order>())).Returns(true);

            var sut = CreateSut();
            var order = sut.CreateOrder("Laptop", 1);

            var result = sut.RemoveOrder(order.Id);

            Assert.True(result);

            _inventoryMock.Verify(x => x.IncreaseStock("Laptop", 1), Times.Once);
            Assert.Empty(sut.GetOrders());
        }

        [Fact]
        public void CreateOrder_CallsReduceStock_AtLeastOnce()
        {
            _inventoryMock.Setup(x => x.CheckStock(It.IsAny<string>(), It.IsAny<int>())).Returns(true);
            _paymentMock.Setup(x => x.ProcessPayment(It.IsAny<Order>())).Returns(true);

            var sut = CreateSut();
            sut.CreateOrder("X", 1);
            sut.CreateOrder("Y", 2);

            _inventoryMock.Verify(x => x.ReduceStock(It.IsAny<string>(), It.IsAny<int>()), Times.AtLeastOnce);
        }
    }
}
