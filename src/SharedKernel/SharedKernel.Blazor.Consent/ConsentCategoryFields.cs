using Microsoft.AspNetCore.Components;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>A fieldset with a checkbox for each category that needs consent.</summary>
internal static class ConsentCategoryFields
{
    /// <summary>Renders the fieldset.</summary>
    /// <param name="texts">The words.</param>
    /// <param name="categories">The categories that get a checkbox.</param>
    /// <param name="granted">The categories whose checkbox is checked.</param>
    /// <param name="idPrefix">The prefix of the element ids.</param>
    /// <returns>The markup.</returns>
    public static RenderFragment Render(ConsentTexts texts, IReadOnlyList<ConsentCategory> categories, IReadOnlyCollection<ConsentCategory> granted, string idPrefix) =>
        builder =>
        {
            builder.OpenElement(0, "fieldset");
            builder.AddAttribute(1, "class", "consent-categories");
            builder.OpenElement(2, "legend");
            builder.AddContent(3, texts.Get(ConsentTexts.ChooseLegend));
            builder.CloseElement();
            foreach (var category in categories)
            {
                var id = $"{idPrefix}-{category.ToString().ToLowerInvariant()}";
                builder.OpenElement(4, "div");
                builder.SetKey(category);
                builder.AddAttribute(5, "class", "consent-category");
                builder.OpenElement(6, "input");
                builder.AddAttribute(7, "type", "checkbox");
                builder.AddAttribute(8, "id", id);
                builder.AddAttribute(9, "name", ConsentForm.CategoriesField);
                builder.AddAttribute(10, "value", category.ToString());
                builder.AddAttribute(11, "checked", granted.Contains(category));
                builder.AddAttribute(12, "aria-describedby", id + "-description");
                builder.CloseElement();
                builder.OpenElement(13, "label");
                builder.AddAttribute(14, "for", id);
                builder.AddContent(15, texts.CategoryName(category));
                builder.CloseElement();
                builder.OpenElement(16, "p");
                builder.AddAttribute(17, "id", id + "-description");
                builder.AddAttribute(18, "class", "consent-category__description");
                builder.AddContent(19, texts.CategoryDescription(category));
                builder.CloseElement();
                builder.CloseElement();
            }

            builder.CloseElement();
        };
}
