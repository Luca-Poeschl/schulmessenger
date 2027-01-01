namespace Schulmessenger.Application.Models.Auth;

public record LoginResultDto(LoginResponseDto LoginResponseDto, IReadOnlyCollection<MessageDto> SystemMessages);