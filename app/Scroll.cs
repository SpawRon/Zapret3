using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
namespace Z3 {
 internal partial class Shell {
    // All workspaces scroll vertically. Keep the system keyboard and wheel behaviour.
    static readonly Style ScrollStyle=(Style)XamlReader.Parse(
      @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
      <Style.Triggers><Trigger Property='Orientation' Value='Vertical'>
      <Setter Property='Width' Value='11'/><Setter Property='Template'>
      <Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'>
      <Grid.Resources>
       <ControlTemplate x:Key='Empty' TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
      </Grid.Resources>
      <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
       <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Template='{StaticResource Empty}'/></Track.DecreaseRepeatButton>
       <Track.Thumb><Thumb MinHeight='20'><Thumb.Template><ControlTemplate TargetType='Thumb'>
        <Border x:Name='thumb' Background='#908B8B8B' CornerRadius='3' Margin='3,3,3,3'/>
        <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Background' Value='#BC929292'/></Trigger></ControlTemplate.Triggers>
       </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
       <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Template='{StaticResource Empty}'/></Track.IncreaseRepeatButton>
      </Track>
      </Grid></ControlTemplate></Setter.Value></Setter>
      </Trigger></Style.Triggers></Style>");
 }
}
