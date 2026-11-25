using Api.Contracts;
using FluentValidation;

namespace Api.Validation;

public sealed class SaveBookValidator : AbstractValidator<SaveBookRequest>
{
    public SaveBookValidator()
    {
        RuleFor(book => book.Isbn).NotEmpty().WithMessage("ISBN обов'язковий.")
            .MaximumLength(32).WithMessage("ISBN має містити до 32 символів.");
        RuleFor(book => book.Title).NotEmpty().WithMessage("Назва обов'язкова.")
            .MaximumLength(200).WithMessage("Назва має містити до 200 символів.");
        RuleFor(book => book.Author).NotEmpty().WithMessage("Автор обов'язковий.")
            .MaximumLength(120).WithMessage("Ім'я автора має містити до 120 символів.");
        RuleFor(book => book.Year).InclusiveBetween(1, DateTime.UtcNow.Year + 1)
            .WithMessage("Вкажіть рік від 1 до наступного календарного року.");
        RuleFor(book => book.Copies).InclusiveBetween(1, 1000)
            .WithMessage("Кількість примірників має бути від 1 до 1000.");
    }
}
