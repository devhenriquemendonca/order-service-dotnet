using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OrderService.Domain.ValueObjects;

namespace OrderService.Infrastructure.Persistence.Configurations;

internal sealed class CurrencyConverter() : ValueConverter<Currency, string>(c => c.Code, code => Currency.From(code));