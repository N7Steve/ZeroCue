using System.Collections.Generic;
using System.Linq;
using Xunit;
using ZeroCue.DataProbe.Models;
using ZeroCue.DataProbe.ViewModels;

namespace ZeroCue.Tests.Ui;

public class MappingInspectorTests
{
    private static AdvancedMappingItem Item(string simple, params string[] gestures)
    {
        var item = new AdvancedMappingItem { SourceName = "Paddle_L4", SimpleTarget = simple };
        foreach (var gesture in new[] { RemapGestureTypes.Simple }.Concat(gestures))
        {
            item.Commands.Add(new AdvancedMappingCommand { GestureType = gesture, SourceName = "Paddle_L4", Target = "B" });
        }

        if (gestures.Contains(RemapGestureTypes.Hold))
        {
            item.HoldTarget = "B";
        }

        return item;
    }

    private static List<string> Types(AdvancedMappingItem item) =>
        MappingInspectorViewModel.BuildGestures(item).Select(gesture => gesture.GestureType).ToList();

    [Fact]
    public void Offers_every_gesture_and_marks_the_assigned_ones()
    {
        var gestures = MappingInspectorViewModel.BuildGestures(Item("B", RemapGestureTypes.Hold)).ToList();

        Assert.Equal(5, gestures.Count);
        Assert.Equal(
            new[] { RemapGestureTypes.Simple, RemapGestureTypes.Hold },
            gestures.Where(gesture => gesture.IsAssigned).Select(gesture => gesture.GestureType));
        Assert.False(gestures[0].CanRemove);
        Assert.True(gestures.Single(gesture => gesture.GestureType == RemapGestureTypes.Hold).CanRemove);
    }

    [Fact]
    public void Shift_modifier_button_only_has_its_primary_action()
    {
        Assert.Equal(new[] { RemapGestureTypes.Simple }, Types(Item("Shift")));
    }

    [Fact]
    public void Profile_held_by_the_primary_action_excludes_hold_and_release()
    {
        var types = Types(Item("Action:LoadProfileHeld:Dune"));

        Assert.DoesNotContain(RemapGestureTypes.Hold, types);
        Assert.DoesNotContain(RemapGestureTypes.PressRelease, types);
        Assert.Contains(RemapGestureTypes.DoubleTap, types);
    }

    [Theory]
    [InlineData("LeftThumb", "L3")]
    [InlineData("RightThumb", "R3")]
    [InlineData("LeftShoulder", "LB")]
    [InlineData("Paddle_L4", "Paddle_L4")]
    [InlineData(null, "")]
    public void Diagram_names_match_the_mapping_groups(string? diagramName, string expected)
    {
        Assert.Equal(expected, MappingInspectorViewModel.NormalizeSource(diagramName));
    }
}
