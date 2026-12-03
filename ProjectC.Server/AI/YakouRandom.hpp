#pragma once

#include <cstddef>
#include <cstdint>
#include <random>
#include <utility>

namespace ProjectC::AI
{
// Fisher–Yates driven by the standardized engine and unbiased rejection
// sampling. std::shuffle's mapping is implementation-defined.
inline void Shuffle(auto& values, std::mt19937_64& random)
{
    for (std::size_t size = values.size(); size > 1; --size)
    {
        auto const bound = static_cast<std::uint64_t>(size);
        auto const threshold = (std::uint64_t{0} - bound) % bound;
        auto value = random();
        while (value < threshold)
        {
            value = random();
        }
        std::swap(values[size - 1], values[static_cast<std::size_t>(value % bound)]);
    }
}
}
