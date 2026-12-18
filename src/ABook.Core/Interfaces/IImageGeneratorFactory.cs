using ABook.Core.Models;

namespace ABook.Core.Interfaces;

/// <summary>Turns a book's (or preset's) image settings into an Allm image client.</summary>
public interface IImageGeneratorFactory
{
    ILlmImageGenerator Create(IImageGenSettings settings);
}
