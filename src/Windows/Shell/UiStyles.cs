using System.Windows;
using System.Windows.Markup;

namespace GameProducerWorkbench;

// A fixed resource dictionary shared by the native pages. It never receives data from records.
internal static class UiStyles
{
    // Update only the local resource values. Existing control templates stay attached.
    internal static void Update(Window window)
    {
        void Color(string name, string key) =>
            window.Resources["Desk." + name] = Ui.Brush(key).CloneCurrentValue();
        Color("Ink", Ui.Ink);
        Color("Secondary", Ui.Secondary);
        Color("Muted", Ui.Muted);
        Color("Accent", Ui.Emerald);
        Color("Selected", Ui.Selected);
        Color("Paper", "#FFFFFF");
        Color("Line", Ui.Line);
        foreach (string role in new[] { "Focus", "Field", "FieldBorder", "Highlight", "Hover",
            "HoverTint", "PressTint", "Thumb", "Primary", "OnPrimary" })
            Color(role, role);
        window.Resources["Desk.Font"] = window.FontFamily;
        window.Resources["Desk.ToolSize"] = Ui.Size(12);
    }

    internal static ResourceDictionary Build() => (ResourceDictionary)XamlReader.Parse("""
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Style x:Key="{x:Static SystemParameters.FocusVisualStyleKey}" TargetType="Control">
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate>
          <Border Margin="1" BorderThickness="1.5" CornerRadius="6" BorderBrush="{DynamicResource Desk.Focus}"/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="Button">
    <Setter Property="Foreground" Value="{DynamicResource Desk.Ink}"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="BorderBrush" Value="Transparent"/>
    <Setter Property="BorderThickness" Value="0"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="HorizontalContentAlignment" Value="Center"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Button">
          <Grid x:Name="face">
            <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                    CornerRadius="7" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                                VerticalAlignment="{TemplateBinding VerticalContentAlignment}" RecognizesAccessKey="False"/>
            </Border>
            <Border x:Name="tint" CornerRadius="7" IsHitTestVisible="False"/>
            <Border x:Name="focus" CornerRadius="9" BorderThickness="2" Margin="-2" IsHitTestVisible="False"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="WindowChrome.IsHitTestVisibleInChrome" Value="True">
              <Setter TargetName="face" Property="Background" Value="Transparent"/>
            </Trigger>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="tint" Property="Background" Value="{DynamicResource Desk.HoverTint}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="focus" Property="BorderBrush" Value="{DynamicResource Desk.Focus}"/>
            </Trigger>
            <Trigger Property="IsPressed" Value="True">
              <Setter TargetName="tint" Property="Background" Value="{DynamicResource Desk.PressTint}"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="face" Property="Opacity" Value="0.48"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="TextBox">
    <Setter Property="Padding" Value="10,6"/>
    <Setter Property="Background" Value="{DynamicResource Desk.Field}"/>
    <Setter Property="BorderBrush" Value="{DynamicResource Desk.FieldBorder}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="Foreground" Value="{DynamicResource Desk.Ink}"/>
    <Setter Property="CaretBrush" Value="{DynamicResource Desk.Accent}"/>
    <Setter Property="SelectionOpacity" Value="0.32"/>
    <Setter Property="SelectionBrush" Value="{DynamicResource Desk.Highlight}"/>
    <Setter Property="VerticalContentAlignment" Value="Center"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="TextBox">
          <Border x:Name="frame" Background="{TemplateBinding Background}" CornerRadius="7"
                  BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}">
            <ScrollViewer x:Name="PART_ContentHost" Focusable="False"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="frame" Property="BorderBrush" Value="{DynamicResource Desk.Accent}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocusWithin" Value="True">
              <Setter TargetName="frame" Property="BorderBrush" Value="{DynamicResource Desk.Focus}"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="frame" Property="Opacity" Value="0.55"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="ComboBoxItem">
    <Setter Property="Foreground" Value="{DynamicResource Desk.Ink}"/>
    <Setter Property="Padding" Value="10,7"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBoxItem">
          <Border x:Name="face" Background="Transparent" CornerRadius="5" Padding="{TemplateBinding Padding}">
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsSelected" Value="True">
              <Setter TargetName="face" Property="Background" Value="{DynamicResource Desk.Selected}"/>
              <Setter Property="Foreground" Value="{DynamicResource Desk.Accent}"/>
            </Trigger>
            <Trigger Property="IsHighlighted" Value="True">
              <Setter TargetName="face" Property="Background" Value="{DynamicResource Desk.Hover}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="ComboBox">
    <Setter Property="Padding" Value="8,3,24,3"/>
    <Setter Property="Background" Value="{DynamicResource Desk.Field}"/>
    <Setter Property="BorderBrush" Value="{DynamicResource Desk.FieldBorder}"/>
    <Setter Property="BorderThickness" Value="1"/>
    <Setter Property="MaxDropDownHeight" Value="336"/>
    <Setter Property="ScrollViewer.HorizontalScrollBarVisibility" Value="Disabled"/>
    <Setter Property="ScrollViewer.VerticalScrollBarVisibility" Value="Auto"/>
    <Setter Property="Foreground" Value="{DynamicResource Desk.Ink}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBox">
          <Grid x:Name="combo">
            <Border x:Name="frame" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                    BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="7">
              <ContentPresenter Margin="{TemplateBinding Padding}" Content="{TemplateBinding SelectionBoxItem}"
                      ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" VerticalAlignment="Center" ClipToBounds="True"
                      ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}"/>
            </Border>
            <ToggleButton Cursor="Hand" Focusable="False" ClickMode="Press"
                IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Grid Background="Transparent">
                    <Path Data="M0 0L4 4 8 0" Stroke="{DynamicResource Desk.Muted}" StrokeThickness="1.2" StrokeLineJoin="Round"
                          HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,11,0"/>
                  </Grid>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <Popup x:Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True"
                   Focusable="False" VerticalOffset="3">
              <Border MinWidth="{Binding ActualWidth,ElementName=combo}" MaxHeight="{TemplateBinding MaxDropDownHeight}"
                      Background="{DynamicResource Desk.Paper}" BorderBrush="{DynamicResource Desk.FieldBorder}" BorderThickness="1" CornerRadius="7" Padding="4">
                <ScrollViewer CanContentScroll="True" VerticalScrollBarVisibility="Auto">
                  <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="frame" Property="BorderBrush" Value="{DynamicResource Desk.Accent}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocusWithin" Value="True">
              <Setter TargetName="frame" Property="BorderBrush" Value="{DynamicResource Desk.Focus}"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter TargetName="frame" Property="Opacity" Value="0.5"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="Expander">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Expander">
          <StackPanel>
            <ToggleButton x:Name="HeaderSite" Content="{TemplateBinding Header}" Cursor="Hand"
                IsChecked="{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border x:Name="bar" Background="Transparent" BorderBrush="Transparent"
                          BorderThickness="1" Padding="3,5" CornerRadius="5">
                    <DockPanel>
                      <Path x:Name="chevron" Data="M0,0 L5,5 L10,0" Stroke="{DynamicResource Desk.Accent}"
                            StrokeThickness="1.7" StrokeLineJoin="Round" Margin="1,0,8,0" VerticalAlignment="Center"/>
                      <ContentPresenter VerticalAlignment="Center"/>
                    </DockPanel>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="bar" Property="Background" Value="{DynamicResource Desk.Hover}"/>
                    </Trigger>
                    <Trigger Property="IsKeyboardFocused" Value="True">
                      <Setter TargetName="bar" Property="BorderBrush" Value="{DynamicResource Desk.Focus}"/>
                    </Trigger>
                    <Trigger Property="IsChecked" Value="True">
                      <Setter TargetName="chevron" Property="Data" Value="M0,5 L5,0 L10,5"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter x:Name="ExpandSite" Visibility="Collapsed"/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property="IsExpanded" Value="True">
              <Setter TargetName="ExpandSite" Property="Visibility" Value="Visible"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key="AppearanceOption" TargetType="RadioButton">
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RadioButton">
          <Grid>
            <Border x:Name="frame" CornerRadius="9" BorderThickness="2" Padding="7,7,7,6"
                    BorderBrush="{DynamicResource Desk.Line}" Background="{DynamicResource Desk.Paper}">
              <ContentPresenter/>
            </Border>
            <Border x:Name="mark" Width="19" Height="19" CornerRadius="10" VerticalAlignment="Bottom"
                    HorizontalAlignment="Right" Margin="0,0,11,11" Visibility="Collapsed"
                    Background="{DynamicResource Desk.Primary}">
              <Path Data="M0,5 L3,8 L10,1" Stroke="{DynamicResource Desk.OnPrimary}" StrokeThickness="1.8"
                    StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"
                    VerticalAlignment="Center" HorizontalAlignment="Center"/>
            </Border>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="frame" Property="BorderBrush" Value="{DynamicResource Desk.FieldBorder}"/>
            </Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="frame" Property="BorderBrush" Value="{DynamicResource Desk.Focus}"/>
              <Setter TargetName="mark" Property="Visibility" Value="Visible"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="frame" Property="Background" Value="{DynamicResource Desk.Hover}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key="PageButton" TargetType="RepeatButton">
    <Setter Property="Focusable" Value="False"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="RepeatButton">
          <Border Background="Transparent"/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="ScrollBar">
    <Setter Property="Width" Value="10"/>
    <Setter Property="MinHeight" Value="12"/>
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ScrollBar">
          <Grid Background="{TemplateBinding Background}">
            <Track x:Name="PART_Track" IsDirectionReversed="True" Focusable="False" Width="10"
                   Orientation="{TemplateBinding Orientation}" ViewportSize="{TemplateBinding ViewportSize}">
              <Track.DecreaseRepeatButton>
                <RepeatButton x:Name="start" Style="{StaticResource PageButton}" Command="ScrollBar.PageUpCommand"/>
              </Track.DecreaseRepeatButton>
              <Track.Thumb>
                <Thumb Focusable="False">
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb">
                      <Border Background="Transparent">
                        <Border x:Name="bar" CornerRadius="4" Margin="2" Background="{DynamicResource Desk.Thumb}"/>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property="IsMouseOver" Value="True">
                          <Setter TargetName="bar" Property="Background" Value="{DynamicResource Desk.Focus}"/>
                        </Trigger>
                        <Trigger Property="IsDragging" Value="True">
                          <Setter TargetName="bar" Property="Background" Value="{DynamicResource Desk.Accent}"/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
              <Track.IncreaseRepeatButton>
                <RepeatButton x:Name="end" Style="{StaticResource PageButton}" Command="ScrollBar.PageDownCommand"/>
              </Track.IncreaseRepeatButton>
            </Track>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="Orientation" Value="Horizontal">
              <Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False"/>
              <Setter TargetName="PART_Track" Property="Width" Value="Auto"/>
              <Setter TargetName="PART_Track" Property="Height" Value="10"/>
              <Setter TargetName="start" Property="Command" Value="ScrollBar.PageLeftCommand"/>
              <Setter TargetName="end" Property="Command" Value="ScrollBar.PageRightCommand"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property="Orientation" Value="Horizontal">
        <Setter Property="Width" Value="Auto"/>
        <Setter Property="Height" Value="10"/>
        <Setter Property="MinHeight" Value="0"/>
      </Trigger>
    </Style.Triggers>
  </Style>
  <Style TargetType="ToolTip">
    <Setter Property="Foreground" Value="{DynamicResource Desk.Ink}"/>
    <Setter Property="Padding" Value="10,7"/>
    <Setter Property="FontSize" Value="{DynamicResource Desk.ToolSize}"/>
    <Setter Property="FontFamily" Value="{DynamicResource Desk.Font}"/>
    <Setter Property="MaxWidth" Value="450"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ToolTip">
          <Border Background="{DynamicResource Desk.Field}" BorderBrush="{DynamicResource Desk.FieldBorder}" BorderThickness="1" CornerRadius="6" Padding="{TemplateBinding Padding}">
            <ContentPresenter><ContentPresenter.Resources><Style TargetType="TextBlock"><Setter Property="TextWrapping" Value="Wrap"/></Style></ContentPresenter.Resources></ContentPresenter>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>
""");
}
