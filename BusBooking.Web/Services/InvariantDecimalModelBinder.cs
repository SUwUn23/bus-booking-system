using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BusBooking.Web.Services;

/// <summary>
/// Input HTML type="number" luôn gửi dấu chấm thập phân (4.5), nhưng culture
/// vi-VN hiểu dấu chấm là phân cách hàng nghìn -> 4.5 thành 45.
/// Binder này thử invariant trước, sau đó mới đến culture hiện tại.
/// </summary>
public sealed class InvariantDecimalModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext ctx)
    {
        var value = ctx.ValueProvider.GetValue(ctx.ModelName);
        if (value == ValueProviderResult.None) return Task.CompletedTask;

        ctx.ModelState.SetModelValue(ctx.ModelName, value);

        var raw = value.FirstValue;
        var laNullable = Nullable.GetUnderlyingType(ctx.ModelMetadata.ModelType) is not null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            if (laNullable)
            {
                ctx.Result = ModelBindingResult.Success(null);
            }
            else
            {
                ctx.ModelState.AddModelError(ctx.ModelName, "Vui lòng nhập giá trị.");
                ctx.Result = ModelBindingResult.Failed();
            }

            return Task.CompletedTask;
        }

        if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var so)
            || decimal.TryParse(raw, NumberStyles.Number, CultureInfo.CurrentCulture, out so))
        {
            ctx.Result = ModelBindingResult.Success(so);
        }
        else
        {
            ctx.ModelState.AddModelError(ctx.ModelName, "Giá trị số không hợp lệ.");
            ctx.Result = ModelBindingResult.Failed();
        }

        return Task.CompletedTask;
    }
}

public sealed class InvariantDecimalModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext ctx)
    {
        var type = ctx.Metadata.ModelType;

        return type == typeof(decimal) || type == typeof(decimal?)
            ? new InvariantDecimalModelBinder()
            : null;
    }
}
