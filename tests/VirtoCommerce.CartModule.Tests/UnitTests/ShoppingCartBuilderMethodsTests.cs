using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using VirtoCommerce.CartModule.Core.Model;
using VirtoCommerce.CartModule.Core.Services;
using VirtoCommerce.CartModule.Data.Services;
using VirtoCommerce.CoreModule.Core.Common;
using VirtoCommerce.PaymentModule.Core.Model;
using VirtoCommerce.PaymentModule.Core.Model.Search;
using VirtoCommerce.PaymentModule.Core.Services;
using VirtoCommerce.ShippingModule.Core.Model;
using VirtoCommerce.ShippingModule.Core.Model.Search;
using VirtoCommerce.ShippingModule.Core.Services;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using Xunit;

namespace VirtoCommerce.CartModule.Tests.UnitTests;

public class ShoppingCartBuilderMethodsTests
{
    private const string StoreId = "Store";
    private const int MethodCount = 250;

    [Fact]
    public async Task GetAvailablePaymentMethodsAsync_ReadsAllPages()
    {
        List<int> takes = [];
        var methods = Enumerable.Range(0, MethodCount).Select(x => (PaymentMethod)new TestPaymentMethod($"payment-{x}")).ToList();
        var paymentSearchService = new Mock<IPaymentMethodsSearchService>();
        paymentSearchService
            .Setup(x => x.SearchAsync(It.IsAny<PaymentMethodsSearchCriteria>(), It.IsAny<bool>()))
            .ReturnsAsync((PaymentMethodsSearchCriteria criteria, bool _) =>
            {
                takes.Add(criteria.Take);
                return new PaymentMethodsSearchResult { TotalCount = methods.Count, Results = [.. methods.Skip(criteria.Skip).Take(criteria.Take)] };
            });

        var builder = CreateBuilder(new Mock<IShippingMethodsSearchService>().Object, paymentSearchService.Object);

        var result = await builder.GetAvailablePaymentMethodsAsync();

        Assert.Equal(methods.Select(x => x.Code), result.Select(x => x.Code));
        AssertPaged(takes);
    }

    [Fact]
    public async Task GetAvailableShippingRatesAsync_ReadsAllPages()
    {
        List<int> takes = [];
        var methods = Enumerable.Range(0, MethodCount).Select(x => (ShippingMethod)new TestShippingMethod($"shipping-{x}")).ToList();
        var shippingSearchService = new Mock<IShippingMethodsSearchService>();
        shippingSearchService
            .Setup(x => x.SearchAsync(It.IsAny<ShippingMethodsSearchCriteria>(), It.IsAny<bool>()))
            .ReturnsAsync((ShippingMethodsSearchCriteria criteria, bool _) =>
            {
                takes.Add(criteria.Take);
                return new ShippingMethodsSearchResult { TotalCount = methods.Count, Results = [.. methods.Skip(criteria.Skip).Take(criteria.Take)] };
            });

        var builder = CreateBuilder(shippingSearchService.Object, new Mock<IPaymentMethodsSearchService>().Object);

        var result = await builder.GetAvailableShippingRatesAsync();

        Assert.Equal(methods.Select(x => x.Code), result.Select(x => x.ShippingMethod.Code));
        AssertPaged(takes);
    }

    private static void AssertPaged(List<int> takes)
    {
        Assert.True(takes.Count > 1);
        Assert.All(takes, x => Assert.NotEqual(int.MaxValue, x));
    }

    private static ShoppingCartBuilder CreateBuilder(IShippingMethodsSearchService shippingSearchService, IPaymentMethodsSearchService paymentSearchService)
    {
        var storeService = new Mock<IStoreService>();
        storeService
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync([new Store { Id = StoreId }]);

        var builder = new ShoppingCartBuilder(
            storeService.Object,
            new Mock<IShoppingCartService>().Object,
            new Mock<IShoppingCartSearchService>().Object,
            shippingSearchService,
            paymentSearchService);

        builder.TakeCart(new ShoppingCart { StoreId = StoreId, Currency = "USD" });

        return builder;
    }

    private sealed class TestPaymentMethod(string code) : PaymentMethod(code)
    {
        public override PaymentMethodType PaymentMethodType => PaymentMethodType.Unknown;

        public override PaymentMethodGroupType PaymentMethodGroupType => PaymentMethodGroupType.Manual;
    }

    private sealed class TestShippingMethod : ShippingMethod
    {
        public TestShippingMethod(string code)
            : base(code)
        {
            IsActive = true;
        }

        public override IEnumerable<ShippingRate> CalculateRates(IEvaluationContext context)
        {
            return [new ShippingRate { ShippingMethod = this }];
        }
    }
}
