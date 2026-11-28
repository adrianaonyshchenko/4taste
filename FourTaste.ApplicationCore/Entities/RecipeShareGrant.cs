using System;

namespace FourTaste.ApplicationCore.Entities
{
    public class RecipeShareGrant
    {
        public int Id { get; set; }

        public string Token { get; set; } = string.Empty;

        public int RecipeId { get; set; }

        public int OwnerUserId { get; set; }

        public string RecipientIdentifier { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }
    }
}