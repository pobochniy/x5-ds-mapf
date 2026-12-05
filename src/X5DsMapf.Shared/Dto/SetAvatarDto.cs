using System.ComponentModel.DataAnnotations;

namespace X5DsMapf.Shared.Dto;

public record SetAvatarDto
{
    [Required]
    [Range(0, 9999)]
    public int AvatarId { get; set; }
}
