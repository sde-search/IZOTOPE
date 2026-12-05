using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Izotope.Core.Constants;

/// <summary>
/// Детерминированный генератор 128-битных TransferId для TigerBeetle.
/// Позволяет безопасно повторять переводы после сетевых сбоев и перезапусков
/// без риска двойного списания (TigerBeetle вернёт CreateTransferStatus.Exists).
/// </summary>
public static class DeterministicTransferId
{
    /// <summary>
    /// Вычисляет 128-битный TransferId из строкового ключа идемпотентности и индекса шага.
    /// Гарантирует, что результат никогда не равен 0 и UInt128.MaxValue (запрещены в TigerBeetle).
    /// </summary>
    public static UInt128 FromKey(string key, uint stepIndex = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var payload = $"{key}:{stepIndex}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));

        var upper = BinaryPrimitives.ReadUInt64BigEndian(hash.AsSpan(0, 8));
        var lower = BinaryPrimitives.ReadUInt64BigEndian(hash.AsSpan(8, 8));
        var value = new UInt128(upper, lower);

        if (value == UInt128.Zero || value == UInt128.MaxValue)
            return UInt128.One;

        return value;
    }

    /// <summary>
    /// Детерминированный ключ для операций часового тика по номеру хода, фазе, сущности и виду операции.
    /// </summary>
    public static string BuildTurnOperationKey(long turn, int phaseOrder, EntityId entityId, string operation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        return $"turn:{turn}:phase:{phaseOrder}:entity:{entityId.Value}:{operation}";
    }
}
