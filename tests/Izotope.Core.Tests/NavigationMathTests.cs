using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

/// <summary>
/// Тесты NavigationMath.CalculateStep.
/// </summary>
public sealed class NavigationMathTests
{
    [Fact]
    public void Step_zero_distance_arrives()
    {
        var result = NavigationMath.CalculateStep(10, 20, 10, 20, 42);
        Assert.True(result.Arrived);
        Assert.Equal(10, result.NewX);
        Assert.Equal(20, result.NewY);
    }

    [Fact]
    public void Step_small_distance_arrives_immediately()
    {
        var result = NavigationMath.CalculateStep(0, 0, 10, 0, 42);
        Assert.True(result.Arrived);
        Assert.Equal(10, result.NewX);
        Assert.Equal(0, result.NewY);
    }

    [Fact]
    public void Step_pure_x_movement()
    {
        // Движение на 100 по X, speed = 42
        var result = NavigationMath.CalculateStep(0, 0, 100, 0, 42);
        Assert.False(result.Arrived);
        Assert.Equal(42, result.NewX);
        Assert.Equal(0, result.NewY);
    }

    [Fact]
    public void Step_pure_y_movement()
    {
        var result = NavigationMath.CalculateStep(0, 0, 0, 100, 42);
        Assert.False(result.Arrived);
        Assert.Equal(0, result.NewX);
        Assert.Equal(42, result.NewY);
    }

    [Fact]
    public void Step_pure_negative_x_movement()
    {
        var result = NavigationMath.CalculateStep(100, 0, 0, 0, 42);
        Assert.False(result.Arrived);
        Assert.Equal(58, result.NewX);
        Assert.Equal(0, result.NewY);
    }

    [Fact]
    public void Step_diagonal_movement()
    {
        // (0,0) -> (100,100), speed=42. Диагональное расстояние ≈ 141.
        // Должен сдвинуться на 42/sqrt(2) ≈ 29 по каждой оси
        var result = NavigationMath.CalculateStep(0, 0, 100, 100, 42);
        Assert.False(result.Arrived);
        // x и y должны быть >0 и <100
        Assert.True(result.NewX > 0);
        Assert.True(result.NewY > 0);
        Assert.True(result.NewX < 100);
        Assert.True(result.NewY < 100);
        // x и y должны быть равны (симметрия)
        Assert.Equal(result.NewX, result.NewY);
    }

    [Fact]
    public void Step_exact_arrival_on_last_step()
    {
        // Расстояние 84, speed=42 -> 2 шага, второй прибывает
        var step1 = NavigationMath.CalculateStep(0, 0, 84, 0, 42);
        Assert.False(step1.Arrived);
        Assert.Equal(42, step1.NewX);

        var step2 = NavigationMath.CalculateStep(42, 0, 84, 0, 42);
        Assert.True(step2.Arrived);
        Assert.Equal(84, step2.NewX);
    }

    [Fact]
    public void Step_negative_to_positive()
    {
        var result = NavigationMath.CalculateStep(-50, -50, 50, 50, 42);
        Assert.False(result.Arrived);
        // Должен сдвинуться в сторону цели
        Assert.True(result.NewX > -50);
        Assert.True(result.NewY > -50);
    }

    [Fact]
    public void Step_zero_speed_defaults_to_1()
    {
        var result = NavigationMath.CalculateStep(0, 0, 100, 0, 0);
        Assert.False(result.Arrived);
        Assert.Equal(1, result.NewX);
    }

    [Fact]
    public void Step_small_speed_moves_at_least_one_unit()
    {
        var result = NavigationMath.CalculateStep(0, 0, 100, 1, 1);
        Assert.False(result.Arrived);
        Assert.Equal(1, result.NewX);
        Assert.Equal(0, result.NewY);
    }

    [Fact]
    public void DirectionTable_cardinal_and_diagonal_vectors_are_integer_exact()
    {
        Assert.Equal((10_000L, 0L), DirectionTable.GetVector(0));
        Assert.Equal((0L, 10_000L), DirectionTable.GetVector(90));
        Assert.Equal((-10_000L, 0L), DirectionTable.GetVector(180));
        Assert.Equal((0L, -10_000L), DirectionTable.GetVector(270));
        Assert.Equal((7_071L, 7_071L), DirectionTable.GetVector(45));
        Assert.Equal((10_000L, 0L), DirectionTable.GetVector(360));
        Assert.Equal((0L, -10_000L), DirectionTable.GetVector(-90));
    }

    [Fact]
    public void Heading_step_moves_in_integers_and_arrives_when_hours_expire()
    {
        var step1 = NavigationMath.CalculateHeadingStep(0, 0, 90, 42, 2);
        Assert.False(step1.Arrived);
        Assert.Equal(0, step1.NewX);
        Assert.Equal(42, step1.NewY);

        var step2 = NavigationMath.CalculateHeadingStep(0, 42, 90, 42, 1);
        Assert.True(step2.Arrived);
        Assert.Equal(0, step2.NewX);
        Assert.Equal(84, step2.NewY);
    }
}