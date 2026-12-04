using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Moq;
using VirtoCommerce.CartModule.Core;
using VirtoCommerce.CartModule.Core.Model;
using VirtoCommerce.CartModule.Core.Services;
using VirtoCommerce.CartModule.Data.Services;
using VirtoCommerce.CartModule.Web.Controllers.Api;
using VirtoCommerce.CoreModule.Core.Common;
using VirtoCommerce.CoreModule.Core.Currency;
using Xunit;

namespace VirtoCommerce.CartModule.Tests.UnitTests
{
    /// <summary>
    /// VCST-7207: cart API permissions, merge source and totals calculation cost.
    /// </summary>
    public class CartModuleSecurityTests
    {
        [Fact]
        public void EveryAction_RequiresACartPermission()
        {
            // A plain [Authorize] lets any back-office login act on any customer's cart
            var actions = typeof(CartModuleController)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(x => x.GetCustomAttributes<HttpMethodAttribute>().Any())
                .ToList();

            var withoutPermission = actions
                .Where(x => !x.GetCustomAttributes<AuthorizeAttribute>().Any(a => a.Policy?.StartsWith("cart:", StringComparison.Ordinal) == true))
                .Select(x => x.Name)
                .ToList();

            Assert.NotEmpty(actions);
            Assert.Empty(withoutPermission);
        }

        [Theory]
        [InlineData(nameof(CartModuleController.GetCart), ModuleConstants.Security.Permissions.Read)]
        [InlineData(nameof(CartModuleController.GetCart), ModuleConstants.Security.Permissions.Create)]
        [InlineData(nameof(CartModuleController.GetCartItemsCount), ModuleConstants.Security.Permissions.Read)]
        [InlineData(nameof(CartModuleController.AddItemToCart), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.ChangeCartItem), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.RemoveCartItem), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.ClearCart), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.MergeWithCart), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.MergeWithCart), ModuleConstants.Security.Permissions.Delete)]
        [InlineData(nameof(CartModuleController.GetAvailableShippingRates), ModuleConstants.Security.Permissions.Read)]
        [InlineData(nameof(CartModuleController.GetAvailableShippingRatesByContext), ModuleConstants.Security.Permissions.Read)]
        [InlineData(nameof(CartModuleController.GetAvailablePaymentMethods), ModuleConstants.Security.Permissions.Read)]
        [InlineData(nameof(CartModuleController.AddCartCoupon), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.RemoveCartCoupon), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.AddOrUpdateCartShipment), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.AddOrUpdateCartPayment), ModuleConstants.Security.Permissions.Update)]
        [InlineData(nameof(CartModuleController.GetCartById), ModuleConstants.Security.Permissions.Read)]
        [InlineData(nameof(CartModuleController.RecalculateTotals), ModuleConstants.Security.Permissions.Read)]
        public void Action_RequiresExpectedPermission(string action, string permission)
        {
            var method = typeof(CartModuleController).GetMethod(action);

            Assert.Contains(method!.GetCustomAttributes<AuthorizeAttribute>(), x => x.Policy == permission);
        }

        [Fact]
        public async Task MergeWithCart_MergesStoredSourceCart_NotTheRequestBody()
        {
            // Arrange
            var shoppingCartService = new Mock<IShoppingCartService>();
            var target = new ShoppingCart { Id = "target" };
            var storedSource = new ShoppingCart { Id = "source", Items = [new LineItem { Id = "stored-item" }] };
            shoppingCartService
                .Setup(x => x.GetAsync(It.Is<IList<string>>(ids => ids.Contains("target")), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([target]);
            shoppingCartService
                .Setup(x => x.GetAsync(It.Is<IList<string>>(ids => ids.Contains("source")), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([storedSource]);

            var builder = new Mock<IShoppingCartBuilder>();
            builder.Setup(x => x.TakeCart(target)).Returns(builder.Object);
            builder.Setup(x => x.MergeWithCartAsync(It.IsAny<ShoppingCart>())).ReturnsAsync(builder.Object);
            builder.Setup(x => x.SaveAsync()).Returns(Task.CompletedTask);

            var controller = new CartModuleController(shoppingCartService.Object, Mock.Of<IShoppingCartSearchService>(), builder.Object, Mock.Of<IShoppingCartTotalsCalculator>());
            var body = new ShoppingCart { Id = "source", Items = [new LineItem { Id = "forged-item", ListPrice = -100 }] };

            // Act
            var result = await controller.MergeWithCart("target", body);

            // Assert
            Assert.IsType<NoContentResult>(result);
            // Carts compare equal by id, so the check is by reference
            builder.Verify(x => x.MergeWithCartAsync(It.Is<ShoppingCart>(c => ReferenceEquals(c, storedSource))), Times.Once);
            builder.Verify(x => x.MergeWithCartAsync(It.Is<ShoppingCart>(c => ReferenceEquals(c, body))), Times.Never);
        }

        [Fact]
        public async Task MergeWithCart_UnknownSourceCart_ReturnsNotFound()
        {
            // Arrange
            var shoppingCartService = new Mock<IShoppingCartService>();
            shoppingCartService
                .Setup(x => x.GetAsync(It.Is<IList<string>>(ids => ids.Contains("target")), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([new ShoppingCart { Id = "target" }]);
            shoppingCartService
                .Setup(x => x.GetAsync(It.Is<IList<string>>(ids => ids.Contains("missing")), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([]);
            var builder = new Mock<IShoppingCartBuilder>();

            var controller = new CartModuleController(shoppingCartService.Object, Mock.Of<IShoppingCartSearchService>(), builder.Object, Mock.Of<IShoppingCartTotalsCalculator>());

            // Act
            var result = await controller.MergeWithCart("target", new ShoppingCart { Id = "missing" });

            // Assert
            Assert.IsType<NotFoundResult>(result);
            builder.Verify(x => x.MergeWithCartAsync(It.IsAny<ShoppingCart>()), Times.Never);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("target")]
        [InlineData("TARGET")]
        public async Task MergeWithCart_NoSourceOrSameCart_ReturnsNotFound(string sourceId)
        {
            // Arrange — merging a cart into itself would delete it
            var shoppingCartService = new Mock<IShoppingCartService>();
            shoppingCartService
                .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([new ShoppingCart { Id = "target" }]);
            var builder = new Mock<IShoppingCartBuilder>();
            var controller = new CartModuleController(shoppingCartService.Object, Mock.Of<IShoppingCartSearchService>(), builder.Object, Mock.Of<IShoppingCartTotalsCalculator>());

            // Act
            var result = await controller.MergeWithCart("target", new ShoppingCart { Id = sourceId });

            // Assert
            Assert.IsType<NotFoundResult>(result);
            builder.Verify(x => x.MergeWithCartAsync(It.IsAny<ShoppingCart>()), Times.Never);
        }

        [Fact]
        public async Task MergeWithCart_UnknownTargetCart_ReturnsNotFound()
        {
            // Arrange
            var shoppingCartService = new Mock<IShoppingCartService>();
            shoppingCartService
                .Setup(x => x.GetAsync(It.Is<IList<string>>(ids => ids.Contains("missing")), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([]);
            shoppingCartService
                .Setup(x => x.GetAsync(It.Is<IList<string>>(ids => ids.Contains("source")), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([new ShoppingCart { Id = "source" }]);
            var builder = new Mock<IShoppingCartBuilder>();
            var controller = new CartModuleController(shoppingCartService.Object, Mock.Of<IShoppingCartSearchService>(), builder.Object, Mock.Of<IShoppingCartTotalsCalculator>());

            // Act
            var result = await controller.MergeWithCart("missing", new ShoppingCart { Id = "source" });

            // Assert
            Assert.IsType<NotFoundResult>(result);
            builder.Verify(x => x.MergeWithCartAsync(It.IsAny<ShoppingCart>()), Times.Never);
        }

        [Fact]
        public void CalculateTotals_ItemsAndShipmentInDifferentCurrencies_TotalsPerCurrency()
        {
            // Arrange — the per-currency grouping keeps each amount in its own currency
            var currencyService = new Mock<ICurrencyService>();
            currencyService.Setup(x => x.GetAllCurrenciesAsync()).ReturnsAsync(
            [
                new Currency(new Language("en-US"), code: "USD") { RoundingPolicy = new DefaultMoneyRoundingPolicy() },
                new Currency(new Language("en-US"), code: "EUR") { RoundingPolicy = new DefaultMoneyRoundingPolicy() },
            ]);
            var calculator = new DefaultShoppingCartTotalsCalculator(currencyService.Object);
            var cart = new ShoppingCart
            {
                Currency = "USD",
                Items =
                [
                    new LineItem { Id = "usd", ProductId = "p1", Quantity = 2, ListPrice = 10, SalePrice = 10, Currency = "USD", SelectedForCheckout = true },
                    new LineItem { Id = "eur", ProductId = "p2", Quantity = 1, ListPrice = 7, SalePrice = 7, Currency = "EUR", SelectedForCheckout = true },
                ],
                Shipments = [new Shipment { Id = "s1", Price = 5, Currency = "EUR" }],
            };

            // Act
            calculator.CalculateTotals(cart);

            // Assert — the cart's own currency holds only the USD items
            Assert.Equal(20m, cart.SubTotal);
            Assert.Equal(0m, cart.ShippingTotal);
        }

        [Fact]
        public void CalculateTotals_ManyCurrencies_RunsInNearLinearTime()
        {
            // Every line item in its own currency made the per-currency scan quadratic
            var currencyService = new Mock<ICurrencyService>();
            currencyService.Setup(x => x.GetAllCurrenciesAsync()).ReturnsAsync([]);
            var calculator = new DefaultShoppingCartTotalsCalculator(currencyService.Object);

            var cart = new ShoppingCart
            {
                Currency = "USD",
                Items = Enumerable.Range(0, 20_000)
                    .Select(i => new LineItem { Id = $"i{i}", ProductId = $"p{i}", Quantity = 1, ListPrice = 1, Currency = $"C{i}", SelectedForCheckout = true })
                    .ToList(),
            };

            var stopwatch = Stopwatch.StartNew();
            Assert.Throws<InvalidOperationException>(() => calculator.CalculateTotals(cart));
            stopwatch.Stop();

            // Unknown currencies are rejected, and the work before that stays linear
            Assert.True(stopwatch.ElapsedMilliseconds < 5_000, $"took {stopwatch.ElapsedMilliseconds} ms");
        }
    }
}
