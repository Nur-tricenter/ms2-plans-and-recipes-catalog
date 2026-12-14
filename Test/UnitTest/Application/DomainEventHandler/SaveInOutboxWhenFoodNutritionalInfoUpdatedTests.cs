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
    public class SaveInOutboxWhenFoodNutritionalInfoUpdatedTests
    {
        private readonly Mock<IOutboxService<DomainEvent>> _outboxServiceMock;
        private readonly SaveInOutboxWhenFoodNutritionalInfoUpdated _handler;

        public SaveInOutboxWhenFoodNutritionalInfoUpdatedTests()
        {
            _outboxServiceMock = new Mock<IOutboxService<DomainEvent>>();
            _handler = new SaveInOutboxWhenFoodNutritionalInfoUpdated(_outboxServiceMock.Object);
        }

        [Fact]
        public async Task Handle_FoodNutritionalInfoUpdated_StagesOutboxMessageWithTheEventAsContent()
        {
            // Arrange
            var notification = new FoodNutritionalInfoUpdated(
                Guid.NewGuid(),
                new NutritionalInfo(100, 52, 0.3m, 14, 0.2m),
                new NutritionalInfo(100, 60, 0.4m, 15, 0.3m));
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
