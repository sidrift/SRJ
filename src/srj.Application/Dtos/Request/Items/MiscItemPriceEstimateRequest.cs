using System.ComponentModel.DataAnnotations;

namespace srj.Application.Dtos.Request.Items
{
    public class MiscItemPriceEstimateRequest
    {
        [Required]
        [Range(1, long.MaxValue)]
        public long CategoryId { get; set; }

        [Required]
        [Range(typeof(decimal), "0.001", "999999")]
        public decimal WeightInGrams { get; set; }
    }
}
