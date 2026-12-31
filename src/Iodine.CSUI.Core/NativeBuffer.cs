using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Holds an unmanaged slab of values allocated from native memory rather than the managed heap.</summary>
/// <typeparam name="T">The type of the values held in the slab.</typeparam>
internal sealed unsafe class NativeBuffer<T> : IDisposable where T : unmanaged
{
    nint _ptr;
    int _length;
    int _holds;
    List<nint>? _outgrown;

    /// <summary>Initializes a new instance of the <see cref="NativeBuffer{T}"/> class.</summary>
    /// <param name="length">The initial number of elements.</param>
    public NativeBuffer(int length = 0)
    {
        if (length > 0)
        {
            _ptr = (nint)NativeMemory.AllocZeroed((nuint)length, (nuint)sizeof(T));
            _length = length;
        }
    }

    /// <summary>Gets the number of elements in the slab.</summary>
    /// <value>The element count.</value>
    public int Length
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _length;
    }

    /// <summary>Gets a reference to the element at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based element index.</param>
    /// <returns>A reference to the element.</returns>
    public ref T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if ((uint)index >= (uint)_length)
            {
                ThrowOutOfRange();
            }

            return ref ((T*)_ptr)[index];
        }
    }

    /// <summary>Returns a span covering the whole slab.</summary>
    /// <returns>The span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan() => new((void*)_ptr, _length);

    /// <summary>Returns a span starting at <paramref name="start"/>.</summary>
    /// <param name="start">The zero-based start index.</param>
    /// <returns>The span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan(int start)
    {
        if ((uint)start > (uint)_length)
        {
            ThrowOutOfRange();
        }

        return new(((T*)_ptr) + start, _length - start);
    }

    /// <summary>Returns a span of <paramref name="length"/> elements starting at <paramref name="start"/>.</summary>
    /// <param name="start">The zero-based start index.</param>
    /// <param name="length">The number of elements.</param>
    /// <returns>The span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan(int start, int length)
    {
        if ((uint)start > (uint)_length || (uint)length > (uint)(_length - start))
        {
            ThrowOutOfRange();
        }

        return new(((T*)_ptr) + start, length);
    }

    /// <summary>
    /// Keeps the memory that spans of the slab are over: until a matching <see cref="Release"/>, a resize moves to new
    /// memory and leaves the old as it was. For the time an app is given a span and may do anything meanwhile.
    /// </summary>
    public void Hold() => _holds++;

    /// <summary>Ends a <see cref="Hold"/>. The last one frees the memory that was outgrown meanwhile.</summary>
    public void Release()
    {
        if (--_holds == 0)
        {
            FreeOutgrown();
        }
    }

    /// <summary>Gets the number of outgrown blocks of memory that a <see cref="Hold"/> keeps.</summary>
    /// <value>The count: 0 when nothing holds the slab.</value>
    internal int Outgrown => _outgrown?.Count ?? 0;

    /// <summary>Changes the slab's element count, preserving existing elements and zeroing any newly added tail.</summary>
    /// <remarks>Spans and references to the old memory are no longer valid, unless a <see cref="Hold"/> keeps it.</remarks>
    /// <param name="newLength">The new element count.</param>
    public void Resize(int newLength)
    {
        if (newLength == _length)
        {
            return;
        }

        if (newLength <= 0)
        {
            Free();
            return;
        }

        nuint bytes = checked((nuint)newLength * (nuint)sizeof(T));
        T* current = (T*)_ptr;
        if (_holds > 0 && current != null)
        {
            T* moved = (T*)NativeMemory.AllocZeroed((nuint)newLength, (nuint)sizeof(T));
            new ReadOnlySpan<T>(current, Math.Min(_length, newLength)).CopyTo(new Span<T>(moved, newLength));
            (_outgrown ??= []).Add(_ptr);
            _ptr = (nint)moved;
            _length = newLength;
            return;
        }

        T* next = current == null
            ? (T*)NativeMemory.AllocZeroed((nuint)newLength, (nuint)sizeof(T))
            : (T*)NativeMemory.Realloc(current, bytes);
        if (current != null && newLength > _length)
        {
            NativeMemory.Clear(next + _length, (nuint)(newLength - _length) * (nuint)sizeof(T));
        }

        _ptr = (nint)next;
        _length = newLength;
    }

    /// <summary>Zeroes the whole slab.</summary>
    public void Clear()
    {
        if (_length > 0)
        {
            NativeMemory.Clear((void*)_ptr, (nuint)_length * (nuint)sizeof(T));
        }
    }

    /// <summary>Zeroes <paramref name="count"/> elements starting at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based start index.</param>
    /// <param name="count">The number of elements to zero.</param>
    public void Clear(int index, int count)
    {
        if (count <= 0)
        {
            return;
        }

        if ((uint)index > (uint)_length || (uint)count > (uint)(_length - index))
        {
            ThrowOutOfRange();
        }

        NativeMemory.Clear(((T*)_ptr) + index, (nuint)count * (nuint)sizeof(T));
    }

    void Free()
    {
        nint ptr = Interlocked.Exchange(ref _ptr, 0);
        _length = 0;
        if (ptr != 0 && _holds > 0)
        {
            (_outgrown ??= []).Add(ptr);
        }
        else if (ptr != 0)
        {
            NativeMemory.Free((void*)ptr);
        }
    }

    void FreeOutgrown()
    {
        if (_outgrown is { Count: > 0 } blocks)
        {
            foreach (nint block in blocks)
            {
                NativeMemory.Free((void*)block);
            }

            blocks.Clear();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Free();
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases native memory if the slab was not disposed.</summary>
    ~NativeBuffer()
    {
        Free();
        FreeOutgrown();
    }

    [DoesNotReturn]
    static void ThrowOutOfRange() => throw new IndexOutOfRangeException("Iodine: index was outside the bounds of the native buffer.");
}
