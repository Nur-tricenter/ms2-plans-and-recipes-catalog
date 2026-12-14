using Catalog.Application.UseCase.DomainEventHandler;
using Catalog.Domain.Event.Food;
using Catalog.Domain.ValueObjects;
using Joseco.DDD.Core.Abstractions;
using Joseco.Outbox.Contracts.Model;
using Joseco.Outbox.Contracts.Service;
using Moq;
using Xunit;

namespace Catalog.Tests.Application
{
    public class SaveInOutboxWhenFoodUpdatedTests
    {
        private readonly Mock<IOutboxService<DomainEvent>> _outboxServiceMock;
        private readonly SaveInOutboxWhenFoodUpdated _handler;

        public SaveInOutboxWhenFoodUpdatedTests()
        {
            _outboxServiceMock = new Mock<IOutboxService<DomainEvent>>();
            _handler = new SaveInOutboxWhenFoodUpdated(_outboxServiceMock.Object);
        }

        [Fact]
        public async Task Handle_FoodUpdated_StagesOutboxMessageWithTheEventAsContent()
        {
            // Arrange
            var notification = new FoodUpdated(
                Guid.NewGuid(),
                new FoodName("MANZANA"),
                new CategoryName("FRUTAS"),
                UnitOfMeasure.Gram,
                new NutritionalInfo(100, 52, 0.3m, 14, 0.2m));
            OutboxMessage<DomainEvent>? staged = null;

            _outboxServiceMock
                .Setup(x => x.AddAsync(It.IsAny<OutboxMessage<DomainEvent>>()))
                .Callback<OutboxMessage<DomainEvent>>(message => staged = message)
                .Returns(Task.CompletedTask);

            // Act
            await _handler.Handle(notification, CancellationToken.None);

            // Assert
            Assert.NotNull(staged);
            Assert.False(staged!.Processed);
            Assert.Same(notification, staged.Content);
            _outboxServiceMock.Verify(
                x => x.AddAsync(It.IsAny<OutboxMessage<DomainEvent>>()),
                Times.Once);
        }
    }
}
