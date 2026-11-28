// O arquivo que o app escreve na pasta do addon (Interface\AddOns\NilbasForever\Inbox.lua). O jogo executa esse
// arquivo no login e no /reload, então nada vindo da internet entra sem conferir: só chaves !NILBAS com caracteres
// de base64, até 10 chaves e 12 000 caracteres cada (os mesmos limites que o addon confere de novo do lado dele).
using System.Text;
using System.Text.RegularExpressions;

namespace InsanosApp.Core;

public static partial class InboxFile
{
    public const int MaxKeys = 10;
    public const int MaxKeyLength = 12000;

    [GeneratedRegex("^!NILBAS:[A-Za-z0-9+/=]+$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("\"(!NILBAS:[A-Za-z0-9+/=]+)\"")]
    private static partial Regex KeyInFile();

    public static bool IsValidKey(string? key) =>
        key is not null && key.Length <= MaxKeyLength && KeyPattern().IsMatch(key);

    /// <summary>As chaves que podem ir para o arquivo, na ordem recebida (a raid mais próxima primeiro).</summary>
    public static IReadOnlyList<string> Sanitize(IEnumerable<string?> keys) =>
        keys.Where(IsValidKey).Select(k => k!).Distinct().Take(MaxKeys).ToList();

    /// <summary>
    /// De quanto em quanto tempo (segundos) o app regrava a hora da checagem ("seen") quando a lista não mudou. O addon
    /// chama de "app off" uma checagem com mais de 15 minutos (o app checa no máximo a cada 10).
    /// </summary>
    public const long SeenEvery = 60;

    [GeneratedRegex(@"^\s*at = (\d+),", RegexOptions.Multiline)]
    private static partial Regex AtInFile();

    [GeneratedRegex(@"^\s*seen = (\d+),", RegexOptions.Multiline)]
    private static partial Regex SeenInFile();

    /// <summary>
    /// O conteúdo de Inbox.lua para estas chaves; "at" é a hora (Unix) em que a lista mudou e "seen" a da última
    /// checagem que deu certo (para o addon saber se o app está ligado).
    /// </summary>
    public static string Render(IEnumerable<string?> keys, long at, long? seen = null)
    {
        var clean = Sanitize(keys);
        var sb = new StringBuilder();
        sb.Append("-- Escrito pelo app Insanos no PC. Não edite: o app reescreve este arquivo sozinho.\n");
        sb.Append("-- Só dados: o addon confere cada chave antes de usar.\n");
        sb.Append("NilbasForeverInbox = {\n");
        sb.Append("    at = ").Append(at).Append(",\n");
        if (seen is long s) sb.Append("    seen = ").Append(s).Append(",\n");
        sb.Append("    raids = {\n");
        foreach (var k in clean) sb.Append("        \"").Append(k).Append("\",\n");
        sb.Append("    },\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    /// <summary>As chaves que já estão num Inbox.lua (vazio se o arquivo não existe ou é o do pacote).</summary>
    public static IReadOnlyList<string> ReadKeys(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var text = File.ReadAllText(path, Encoding.UTF8);
            return KeyInFile().Matches(text).Select(m => m.Groups[1].Value).ToList();
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    /// <summary>Um número gravado no arquivo ("at" ou "seen"), ou null se não tem.</summary>
    private static long? ReadNumber(string path, Regex pattern)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var m = pattern.Match(File.ReadAllText(path, Encoding.UTF8));
            return m.Success && long.TryParse(m.Groups[1].Value, out var v) ? v : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>A hora da última checagem gravada no arquivo ("seen"), ou null se não tem.</summary>
    public static long? ReadSeen(string path) => ReadNumber(path, SeenInFile());

    /// <summary>
    /// Escreve o arquivo de forma atômica (arquivo temporário e troca), para o jogo nunca ler um arquivo pela metade.
    /// Lista nova: escreve com "at" e "seen" = agora e devolve true. Mesma lista: mantém o "at" e só regrava o "seen"
    /// quando ele tem mais de <see cref="SeenEvery"/> segundos; devolve false (a lista não mudou).
    /// </summary>
    public static bool WriteIfChanged(string path, IEnumerable<string?> keys, long now)
    {
        var clean = Sanitize(keys);
        if (File.Exists(path) && ReadKeys(path).SequenceEqual(clean))
        {
            var at = ReadNumber(path, AtInFile());
            var seen = ReadSeen(path);
            if (at is long && seen is long s && s <= now && now - s < SeenEvery) return false;
            Save(path, Render(clean, at ?? now, now));
            return false;
        }
        Save(path, Render(clean, now, now));
        return true;
    }

    private static void Save(string path, string text)
    {
        var dir = Path.GetDirectoryName(path)!;
        var tmp = Path.Combine(dir, "Inbox.lua.tmp");
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }
}
