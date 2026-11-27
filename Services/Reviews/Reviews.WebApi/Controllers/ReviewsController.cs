using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using TrailRent.Reviews.WebApi.Infrastructure;

namespace TrailRent.Reviews.WebApi.Controllers;

public sealed record CreateReviewRequest(int ProductId, string ProductName, string Author, int Rating, string Text);

[ApiController]
[Route("api/reviews")]
public sealed class ReviewsController(ReviewsMongoContext mongo) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<Review>> List([FromQuery] int? productId, CancellationToken ct)
    {
        var filter = productId is null ? Builders<Review>.Filter.Empty : Builders<Review>.Filter.Eq(r => r.ProductId, productId.Value);
        return await mongo.Reviews.Find(filter).SortByDescending(r => r.CreatedAt).Limit(100).ToListAsync(ct);
    }

    [HttpPost]
    public async Task<ActionResult<Review>> Create(CreateReviewRequest request, CancellationToken ct)
    {
        if (request.Rating is < 1 or > 5) return ValidationProblem("Rating must be between 1 and 5.");
        var review = new Review
        {
            ProductId = request.ProductId, ProductName = request.ProductName,
            Author = request.Author, Rating = request.Rating, Text = request.Text,
        };
        await mongo.Reviews.InsertOneAsync(review, cancellationToken: ct);
        return Created($"/api/reviews?productId={review.ProductId}", review);
    }
}
