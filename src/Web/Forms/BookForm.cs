using System.ComponentModel.DataAnnotations;
using Contracts;

namespace Web.Forms;

public sealed class BookForm
{
    [Required(ErrorMessage = "Введіть ISBN.")]
    [StringLength(32, ErrorMessage = "ISBN має містити до 32 символів.")]
    public string Isbn { get; set; } = "";

    [Required(ErrorMessage = "Введіть назву видання.")]
    [StringLength(200, ErrorMessage = "Назва має містити до 200 символів.")]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "Введіть ім’я автора.")]
    [StringLength(120, ErrorMessage = "Ім’я автора має містити до 120 символів.")]
    public string Author { get; set; } = "";

    [Required(ErrorMessage = "Введіть рік видання.")]
    [Range(1, 9999, ErrorMessage = "Введіть рік від 1 до 9999.")]
    public int? Year { get; set; }

    [Required(ErrorMessage = "Введіть кількість примірників.")]
    [Range(1, 1000, ErrorMessage = "Введіть кількість від 1 до 1000.")]
    public int? Copies { get; set; } = 1;

    public SaveBookRequest ToRequest() => new(Isbn.Trim(), Title.Trim(), Author.Trim(), Year!.Value, Copies!.Value);

    public static BookForm From(BookResponse book) => new()
    {
        Isbn = book.Isbn,
        Title = book.Title,
        Author = book.Author ?? "",
        Year = book.Year,
        Copies = book.Copies
    };
}
