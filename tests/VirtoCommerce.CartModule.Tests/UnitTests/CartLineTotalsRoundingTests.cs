using System.Linq;
using Moq;
using VirtoCommerce.CartModule.Core.Model;
using VirtoCommerce.CartModule.Data.Services;
using VirtoCommerce.CoreModule.Core.Common;
using VirtoCommerce.CoreModule.Core.Currency;
using Xunit;

namespace VirtoCommerce.CartModule.Tests.UnitTests
{
    // VCST-6824: the unit price is rounded once, as the catalog shows it, and the line is that price times the quantity,
    // so the line and the cart total match the unit price shown in the catalog under any currency rounding policy
    public class CartLineTotalsRoundingTests
    {
        [Theory]
        //           RoundingType,  Digits, ListPrice, SalePrice, Tax,    Qty, PlacedPriceWithTax, ExtendedPriceWithTax, CartTotal
        [InlineData("Rounding001",    2,    12.5549,    6.52,     0.20,    1,     7.82,               7.82,                7.82)]
        [InlineData("Rounding001",    2,    12.5649,    6.53,     0.21,    1,     7.90,               7.90,                7.90)]
        [InlineData("Rounding001",    0,    10.50,      7.20,     0.20,    1,     8,                  8,                   8)]
        [InlineData("Rounding001",    0,    10.50,      7.20,     0,       1,     7,                  7,                   7)]
        [InlineData("Rounding005Up",  2,    19.99,     14.97,     0.081,   3,    16.25,              48.65,               48.65)]
        [InlineData("Rounding001",    2,    20.00,     15.00,     0.20,    2,    18.00,              36.00,               36.00)]
        public void CalculateTotals_SingleLine_LineAndCartTotalMatchUnitPrice(string roundingType, int digits, decimal listPrice, decimal salePrice, decimal tax, int quantity,
            decimal expectedPlacedPriceWithTax, decimal expectedExtendedPriceWithTax, decimal expectedCartTotal)
        {
            // Arrange
            var currency = CreateCurrency(roundingType, digits);
            var lineItem = CreateLineItem(listPrice, salePrice, tax, quantity);
            var cart = new ShoppingCart { Currency = currency.Code, Items = [lineItem] };

            // Act
            CreateCalculator(currency).CalculateTotals(cart);

            // Assert
            Assert.Equal(expectedPlacedPriceWithTax, currency.RoundingPolicy.RoundMoney(lineItem.PlacedPriceWithTax, currency));
            Assert.Equal(expectedExtendedPriceWithTax, lineItem.ExtendedPriceWithTax);
            Assert.Equal(expectedCartTotal, cart.Total);
            Assert.Equal(lineItem.ExtendedPrice, lineItem.ListTotal - lineItem.DiscountTotal);
            Assert.Equal(lineItem.ExtendedPriceWithTax, lineItem.ExtendedPrice + lineItem.TaxTotal);
        }

        [Theory]
        //           RoundingType,    Digits, ListPrice, SalePrice, Tax,  Qty, PlacedPrice, ExtendedPrice, ExtendedPriceWithTax
        [InlineData("Rounding001",      0,    10.50,      7.20,     0.20,  3,    7,           21,            25)]
        [InlineData("Rounding005Up",    2,    24.99,      8.01,     0.21,  3,    8.05,        24.15,         29.25)]
        [InlineData("Rounding001",      2,    12.5549,    6.37,     0.20,  5,    6.37,        31.85,         38.22)]
        [InlineData("Rounding005Down",  2,     9.99,      9.99,     0,     3,    9.95,        29.85,         29.85)]
        public void CalculateTotals_UnitPriceTimesQuantityEqualsLine(string roundingType, int digits, decimal listPrice, decimal salePrice, decimal tax, int quantity,
            decimal expectedPlacedPrice, decimal expectedExtendedPrice, decimal expectedExtendedPriceWithTax)
        {
            // Arrange
            var currency = CreateCurrency(roundingType, digits);
            var lineItem = CreateLineItem(listPrice, salePrice, tax, quantity);
            var cart = new ShoppingCart { Currency = currency.Code, Items = [lineItem] };

            // Act
            CreateCalculator(currency).CalculateTotals(cart);

            // Assert
            Assert.Equal(expectedPlacedPrice, lineItem.PlacedPrice);
            Assert.Equal(expectedExtendedPrice, lineItem.ExtendedPrice);
            Assert.Equal(lineItem.PlacedPrice * quantity, lineItem.ExtendedPrice);
            Assert.Equal(expectedExtendedPriceWithTax, lineItem.ExtendedPriceWithTax);
            Assert.Equal(expectedExtendedPriceWithTax, cart.Total);
            Assert.Equal(lineItem.ExtendedPrice, lineItem.ListTotal - lineItem.DiscountTotal);
            Assert.Equal(lineItem.ExtendedPriceWithTax, lineItem.ExtendedPrice + lineItem.TaxTotal);
        }

        [Fact]
        public void CalculateTotals_PromotionOnMidpoint_PriceIsRoundedAndDiscountIsTheRemainder()
        {
            // Arrange: 10% off 49.95 = 44.955
            var currency = CreateCurrency("Rounding001", 2);
            var lineItem = CreateLineItem(49.95m, 49.95m, 0.21m, 2);
            lineItem.DiscountAmount = 4.995m;
            var cart = new ShoppingCart { Currency = currency.Code, Items = [lineItem] };

            // Act
            CreateCalculator(currency).CalculateTotals(cart);

            // Assert
            Assert.Equal(44.96m, lineItem.PlacedPrice);
            Assert.Equal(89.92m, lineItem.ExtendedPrice);
            Assert.Equal(9.98m, lineItem.DiscountTotal);
            Assert.Equal(108.80m, lineItem.ExtendedPriceWithTax);
            Assert.Equal(4.995m, lineItem.DiscountAmount);
        }

        [Fact]
        public void CalculateTotals_Twice_SameResult()
        {
            // Arrange
            var currency = CreateCurrency("Rounding005Up", 2);
            var lineItem = CreateLineItem(24.99m, 8.01m, 0.21m, 3);
            var cart = new ShoppingCart { Currency = currency.Code, Items = [lineItem] };
            var calculator = CreateCalculator(currency);
            calculator.CalculateTotals(cart);
            var first = (lineItem.PlacedPrice, lineItem.ExtendedPrice, lineItem.ExtendedPriceWithTax, cart.Total);

            // Act
            calculator.CalculateTotals(cart);

            // Assert
            Assert.Equal(first, (lineItem.PlacedPrice, lineItem.ExtendedPrice, lineItem.ExtendedPriceWithTax, cart.Total));
        }

        [Fact]
        public void CalculateTotals_SeveralLines_CartTotalIsSumOfLines()
        {
            // Arrange
            var currency = CreateCurrency("Rounding001", 2);
            var cart = new ShoppingCart
            {
                Currency = currency.Code,
                Items =
                [
                    CreateLineItem(12.5549m, 6.52m, 0.20m, 3),
                    CreateLineItem(20.00m, 15.00m, 0.20m, 2),
                    CreateLineItem(10.0049m, 8.0049m, 0.20m, 5),
                    CreateLineItem(12.5649m, 6.53m, 0.20m, 7),
                ],
            };

            // Act
            CreateCalculator(currency).CalculateTotals(cart);

            // Assert
            Assert.Equal(cart.Items.Sum(x => x.ListTotal), cart.SubTotal);
            Assert.Equal(cart.Items.Sum(x => x.DiscountTotal), cart.SubTotalDiscount);
            Assert.Equal(cart.Items.Sum(x => x.ExtendedPrice), cart.SubTotal - cart.SubTotalDiscount);
            Assert.Equal(cart.Items.Sum(x => x.ExtendedPriceWithTax), cart.Total);
        }

        [Fact]
        public void CalculateTotals_CashRounding_UnitPriceIsRoundedToTheCashStep()
        {
            // Arrange
            var currency = CreateCurrency("Rounding005Down", 2);
            var lineItem = CreateLineItem(9.99m, 9.99m, 0m, 3);
            var cart = new ShoppingCart { Currency = currency.Code, Items = [lineItem] };

            // Act
            CreateCalculator(currency).CalculateTotals(cart);

            // Assert: 9.99 -> 9.95, x 3 = 29.85
            Assert.Equal(9.95m, lineItem.PlacedPrice);
            Assert.Equal(29.85m, lineItem.ExtendedPrice);
            Assert.Equal(29.85m, cart.Total);
        }

        private static LineItem CreateLineItem(decimal listPrice, decimal salePrice, decimal tax, int quantity)
        {
            return new LineItem
            {
                ListPrice = listPrice,
                SalePrice = salePrice,
                DiscountAmount = listPrice - salePrice,
                TaxPercentRate = tax,
                Quantity = quantity,
                Currency = "TST",
                SelectedForCheckout = true,
            };
        }

        private static Currency CreateCurrency(string roundingType, int digits)
        {
            return new Currency(new Language("en-US"), code: "TST")
            {
                DecimalDigits = digits,
                RoundingType = roundingType,
                MidpointRounding = "AwayFromZero",
                RoundingPolicy = new DefaultMoneyRoundingPolicy(),
            };
        }

        private static DefaultShoppingCartTotalsCalculator CreateCalculator(Currency currency)
        {
            var currencyServiceMock = new Mock<ICurrencyService>();
            currencyServiceMock.Setup(x => x.GetAllCurrenciesAsync()).ReturnsAsync([currency]);
            return new DefaultShoppingCartTotalsCalculator(currencyServiceMock.Object);
        }
    }
}
