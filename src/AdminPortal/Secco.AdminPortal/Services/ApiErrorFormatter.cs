using System.Text.Json;

namespace Secco.AdminPortal.Services;

/// <summary>
/// Traduz uma falha de um client NSwag (status + corpo) numa mensagem amigável ao operador,
/// extraindo o <c>detail</c> do ProblemDetails quando disponível. Genérico — serve para os
/// <c>ApiException</c> do SecureGate e do LogStream (tipos distintos, mesmo formato de erro).
/// Não expõe corpo bruto nem stack traces (ADR-0020).
/// </summary>
public static class ApiErrorFormatter
{
	/// <summary>Descreve a falha para exibição na UI.</summary>
	/// <param name="statusCode">Status HTTP da resposta.</param>
	/// <param name="responseBody">Corpo da resposta (ProblemDetails, se houver).</param>
	public static string Describe(int statusCode, string? responseBody)
	{
		if (statusCode == 401)
		{
			return "Sessão expirada ou sem autorização. Faça login novamente.";
		}

		var (detail, title) = TryReadProblem(responseBody);

		// 403 da política de autorização vem sem corpo; o recusado por regra do SecureGate traz o motivo no detail.
		// O title ("Forbidden") não diz nada a mais que a mensagem genérica.
		if (statusCode == 403)
		{
			return detail ?? "Você não tem permissão para esta operação.";
		}

		if ((detail ?? title) is { } text)
		{
			return text;
		}

		return $"Não foi possível concluir a operação (HTTP {statusCode}).";
	}

	private static (string? Detail, string? Title) TryReadProblem(string? body)
	{
		if (string.IsNullOrWhiteSpace(body))
		{
			return (null, null);
		}

		try
		{
			using var document = JsonDocument.Parse(body);

			return (ReadText(document.RootElement, "detail"), ReadText(document.RootElement, "title"));
		}
		catch (JsonException)
		{
			// Corpo não-JSON — cai na mensagem genérica
			return (null, null);
		}
	}

	private static string? ReadText(JsonElement root, string property) =>
		root.ValueKind == JsonValueKind.Object
		&& root.TryGetProperty(property, out var value)
		&& value.ValueKind == JsonValueKind.String
		&& value.GetString() is { Length: > 0 } text
			? text
			: null;
}
