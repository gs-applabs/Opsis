// Opsis shell engine: restyles the Windows 11 taskbar from inside Explorer through the XAML Diagnostics API
// (xamlom.h). Written for Opsis; contains no third-party mod code.
//
// Safety rules of this module:
//  * it only lays held animations over properties of a few named elements, so the original values stay untouched;
//  * it does nothing without a living Opsis process: when the owner exits, the original look is restored;
//  * no exception may leave a callback: a failure here must never take Explorer down.
#include <windows.h>
#undef GetCurrentTime   // the macro breaks Storyboard::GetCurrentTime in the XAML headers
#include <share.h>
#include <ocidl.h>
#include <xamlom.h>
#include <unknwn.h>
#include <cstdio>
#include <map>
#include <mutex>
#include <string>
#include <vector>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Storage.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Media.Animation.h>
#include <winrt/Windows.UI.Xaml.Media.Imaging.h>
#include <winrt/Windows.UI.Xaml.Automation.h>
#include <winrt/Windows.UI.Xaml.Shapes.h>

namespace wux = winrt::Windows::UI::Xaml;

// {6B1E6F0E-9C1A-4B8E-A7B4-2F5C0D3E91A7}  (the same value is in src/Services/ShellEngine.cs)
static constexpr CLSID CLSID_OpsisShellTap = { 0x6b1e6f0e, 0x9c1a, 0x4b8e, { 0xa7, 0xb4, 0x2f, 0x5c, 0x0d, 0x3e, 0x91, 0xa7 } };
static constexpr wchar_t SettingsKey[] = L"Software\\Opsis\\ShellEngine";
static constexpr wchar_t ChangedEvent[] = L"Local\\Opsis.ShellEngine.Changed";

enum class Mode : DWORD { Windows = 0, Clear = 1, Colour = 2, Acrylic = 3 };
struct Config
{
    Mode mode = Mode::Windows; DWORD argb = 0; DWORD owner = 0; DWORD text = 0;   // text: 0 Windows, 1 light text, 2 dark text
    DWORD shape = 0;    // taskbar: 1 rounded, 2 floating
    DWORD hide = 0;     // bit mask of hidden elements (taskbar: clock, control centre, tray icons; Start: sections)
    DWORD icon = 0;     // taskbar app icon size in pixels
    DWORD clock = 0;    // taskbar clock format, an index into ClockFormats
    DWORD corner = 0;   // Start menu corners: 1 square, 2 large
    std::wstring button;    // taskbar: picture for the Start button (a file written by Opsis), empty = Windows
    DWORD width = 0;        // taskbar: width of the Start button with that picture, 0 = unchanged
    bool SameLook(Config const& o) const
    {
        return mode == o.mode && argb == o.argb && text == o.text && shape == o.shape && hide == o.hide &&
            icon == o.icon && clock == o.clock && corner == o.corner && button == o.button && width == o.width;
    }
};

// The Start menu runs in an app container: it cannot read our registry key or see our events, so Opsis puts the
// settings (and a heartbeat) on the Start window itself, and reads the answers from it.
static bool g_start = false;
static HWND g_window = nullptr;

static std::wstring Property(const wchar_t* name) { return std::wstring(L"OpsisShell.") + name; }

static void Answer(const wchar_t* name, DWORD value) noexcept
{
    if (g_start) SetPropW(g_window, Property(name).c_str(), reinterpret_cast<HANDLE>(static_cast<ULONG_PTR>(value)));
    else RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, name, REG_DWORD, &value, sizeof(value));
}

static DWORD ReadValue(const wchar_t* name)
{
    if (g_start) return static_cast<DWORD>(reinterpret_cast<ULONG_PTR>(GetPropW(g_window, Property(name).c_str())));
    DWORD value = 0, size = sizeof(value);
    if (RegGetValueW(HKEY_CURRENT_USER, SettingsKey, name, RRF_RT_REG_DWORD, nullptr, &value, &size) != ERROR_SUCCESS) return 0;
    return value;
}

static Config ReadConfig()
{
    Config c;
    DWORD mode = ReadValue(L"Mode");
    c.mode = mode <= 3 ? static_cast<Mode>(mode) : Mode::Windows;
    c.argb = ReadValue(L"Color");
    c.owner = ReadValue(L"Owner");
    c.text = ReadValue(L"Text");
    c.shape = ReadValue(L"Shape");
    c.hide = ReadValue(L"Hide");
    c.icon = ReadValue(L"Icon");
    c.clock = ReadValue(L"Clock");
    c.corner = ReadValue(L"Corner");
    if (!g_start)
    {
        wchar_t path[MAX_PATH]{}; DWORD size = sizeof(path);
        if (RegGetValueW(HKEY_CURRENT_USER, SettingsKey, L"ButtonImage", RRF_RT_REG_SZ, nullptr, path, &size) == ERROR_SUCCESS &&
            path[0] != 0 && GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES) c.button = path;
        c.width = ReadValue(L"ButtonWidth");
        if (c.width > 160 || c.button.empty()) c.width = 0;
    }
    if (c.icon > 40) c.icon = 0;
    if (c.clock > 3) c.clock = 0;
    return c;
}

// The chosen look is laid over the property by a held animation: the original value (including its theme
// resource) is never touched, so removing the look is exact.
enum class Kind { TaskbarFill, TaskbarStroke, StartSurface, Hidden, Icon, Time, Date, StartPanel, StartLogo };
struct Target
{
    winrt::weak_ref<wux::FrameworkElement> element;
    Kind kind = Kind::TaskbarFill;
    DWORD bit = 0;          // Hidden: which choice hides this element
    bool detached = false;  // taken out of the tree
    std::wstring text;      // Time, Date: what is shown now
    wux::Media::Animation::Storyboard overlay{ nullptr };
};

static std::recursive_mutex g_lock;
static std::map<InstanceHandle, Target> g_targets;

// Taskbar and tray roots: their theme decides the colour of the clock, icons and labels.
struct ThemeTarget { winrt::weak_ref<wux::FrameworkElement> element; wux::ElementTheme original{ wux::ElementTheme::Default }; bool changed = false; bool watched = false; };
static thread_local bool t_theming = false;
static std::map<InstanceHandle, ThemeTarget> g_themes;
static std::map<InstanceHandle, std::pair<std::wstring, InstanceHandle>> g_tree;   // handle -> (type, parent)
static Config g_config;
static bool g_hadTaskbar = false;
static FILE* g_trace = nullptr;   // HKCU ...\ShellEngine Trace=1: the element tree goes to %LOCALAPPDATA%\Opsis

static void OpenTrace() noexcept
{
    if (!ReadValue(L"Trace")) return;
    // Not %TEMP%: on servers Explorer has its own per-session temporary folder.
    wchar_t path[MAX_PATH]{};
    // The Start menu may write only inside its own package folder.
    std::wstring folder;
    if (g_start)
    {
        try { folder = winrt::Windows::Storage::ApplicationData::Current().TemporaryFolder().Path(); }
        catch (...) { return; }
    }
    else
    {
        DWORD length = GetEnvironmentVariableW(L"LOCALAPPDATA", path, MAX_PATH);
        if (!length || length > MAX_PATH - 40) return;
        folder = path;
    }
    std::wstring file = folder + L"\\Opsis";
    CreateDirectoryW(file.c_str(), nullptr);
    file += L"\\OpsisShell-tree.txt";
    g_trace = _wfsopen(file.c_str(), L"w, ccs=UTF-8", _SH_DENYNO);
}

static winrt::Windows::UI::Color ToColor(DWORD argb)
{
    return { static_cast<uint8_t>(argb >> 24), static_cast<uint8_t>(argb >> 16), static_cast<uint8_t>(argb >> 8), static_cast<uint8_t>(argb) };
}

// Tells Opsis how many taskbar backgrounds were found, so it can say when a Windows update changed the taskbar.
static void Report() noexcept
{
    DWORD count = 0;
    {
        std::lock_guard guard(g_lock);
        for (auto const& entry : g_targets)
            if ((entry.second.kind == Kind::TaskbarFill || entry.second.kind == Kind::StartSurface) && entry.second.element.get()) count++;
    }
    Answer(L"Painted", count);
}

// Own formats only: nothing typed by anyone reaches the formatting functions.
static std::wstring ClockText(Kind kind, DWORD format)
{
    static constexpr const wchar_t* times[] = { L"", L"HH:mm:ss", L"HH:mm", L"h:mm tt" };
    static constexpr const wchar_t* dates[] = { L"", L"ddd d MMM", L"dd/MM/yyyy", L"dddd d MMMM" };
    if (format == 0 || format > 3) return L"";
    wchar_t text[128]{};
    if (kind == Kind::Time) GetTimeFormatEx(LOCALE_NAME_USER_DEFAULT, 0, nullptr, times[format], text, 128);
    else GetDateFormatEx(LOCALE_NAME_USER_DEFAULT, 0, nullptr, dates[format], text, 128, nullptr);
    return text;
}

static void Lay(wux::Media::Animation::Storyboard const& overlay, wux::FrameworkElement const& element, const wchar_t* property,
    winrt::Windows::Foundation::IInspectable const& value)
{
    wux::Media::Animation::DiscreteObjectKeyFrame frame;
    frame.KeyTime(wux::Media::Animation::KeyTime{ winrt::Windows::Foundation::TimeSpan{ 0 } });
    frame.Value(value);
    wux::Media::Animation::ObjectAnimationUsingKeyFrames animation;
    animation.EnableDependentAnimation(true);   // margins, sizes and visibility move the layout
    animation.KeyFrames().Append(frame);
    wux::Media::Animation::Storyboard::SetTarget(animation, element);
    wux::Media::Animation::Storyboard::SetTargetProperty(animation, property);
    overlay.Children().Append(animation);
}

static wux::Media::Brush Surface(Config const& config, winrt::Windows::UI::Color colour)
{
    if (config.mode == Mode::Acrylic)
    {
        wux::Media::AcrylicBrush acrylic;
        acrylic.BackgroundSource(wux::Media::AcrylicBackgroundSource::HostBackdrop);
        auto tint = colour; tint.A = 255;
        acrylic.TintColor(tint);
        acrylic.TintOpacity(colour.A / 255.0);
        acrylic.FallbackColor(tint);
        return acrylic;
    }
    return wux::Media::SolidColorBrush(colour);
}

// The search, task view and widgets buttons are built like the Start button: only the identifier tells them apart.
static bool IsStartButton(wux::DependencyObject element)
{
    for (int depth = 0; element && depth < 4; depth++)
    {
        if (wux::Automation::AutomationProperties::GetAutomationId(element) == L"StartButton") return true;
        element = wux::Media::VisualTreeHelper::GetParent(element);
    }
    return false;
}

// Runs on the element's own UI thread.
static void Paint(wux::FrameworkElement const& element, Target& target, Config const& config) noexcept
{
    try
    {
        if (target.overlay) { target.overlay.Stop(); target.overlay = nullptr; }
        wux::Media::Animation::Storyboard overlay;
        auto colour = ToColor(config.argb);
        if (config.mode == Mode::Clear) colour.A = 0;
        switch (target.kind)
        {
        case Kind::TaskbarFill:
            if (config.mode != Mode::Windows) Lay(overlay, element, L"Fill", Surface(config, colour));
            if (config.shape != 0)
            {
                Lay(overlay, element, L"RadiusX", winrt::box_value(12.0));
                Lay(overlay, element, L"RadiusY", winrt::box_value(12.0));
            }
            if (config.shape == 2) Lay(overlay, element, L"Margin", winrt::box_value(wux::Thickness{ 8, 4, 8, 4 }));
            break;
        case Kind::TaskbarStroke:   // the separator line disappears in every custom look
            if (config.mode != Mode::Windows || config.shape != 0)
                Lay(overlay, element, L"Fill", wux::Media::SolidColorBrush(winrt::Windows::UI::Color{ 0, 0, 0, 0 }));
            break;
        case Kind::StartSurface:
            if (config.mode != Mode::Windows) Lay(overlay, element, L"Background", Surface(config, colour));
            if (config.corner != 0)
            {
                double radius = config.corner == 1 ? 0.0 : 24.0;
                Lay(overlay, element, L"CornerRadius", winrt::box_value(wux::CornerRadius{ radius, radius, radius, radius }));
            }
            break;
        case Kind::Hidden:
            if (config.hide & target.bit) Lay(overlay, element, L"Visibility", winrt::box_value(wux::Visibility::Collapsed));
            break;
        case Kind::Icon:
            if (config.icon != 0)
            {
                Lay(overlay, element, L"Width", winrt::box_value(static_cast<double>(config.icon)));
                Lay(overlay, element, L"Height", winrt::box_value(static_cast<double>(config.icon)));
            }
            break;
        case Kind::Time:
        case Kind::Date:
            target.text = ClockText(target.kind, config.clock);
            if (!target.text.empty()) Lay(overlay, element, L"Text", winrt::box_value(winrt::hstring(target.text)));
            break;
        case Kind::StartPanel:
            if (!config.button.empty() && IsStartButton(element))
            {
                wux::Media::ImageBrush brush;
                brush.ImageSource(wux::Media::Imaging::BitmapImage(winrt::Windows::Foundation::Uri(config.button)));
                brush.Stretch(wux::Media::Stretch::Uniform);
                Lay(overlay, element, L"Background", brush);
                if (config.width != 0)
                {
                    // The panel alone does not get wider: the button around it decides.
                    double width = static_cast<double>(config.width);
                    wux::DependencyObject node = element;
                    for (int depth = 0; node && depth < 4; depth++, node = wux::Media::VisualTreeHelper::GetParent(node))
                        if (auto part = node.try_as<wux::FrameworkElement>())
                        {
                            Lay(overlay, part, L"MinWidth", winrt::box_value(width));
                            Lay(overlay, part, L"Width", winrt::box_value(width));
                            if (winrt::get_class_name(part) == L"Taskbar.ExperienceToggleButton") break;
                        }
                }
            }
            break;
        case Kind::StartLogo:
            if (!config.button.empty() && IsStartButton(element)) Lay(overlay, element, L"Opacity", winrt::box_value(0.0));
            break;
        }
        if (overlay.Children().Size() == 0) return;
        overlay.Begin();
        target.overlay = overlay;
    }
    catch (...) {}
}

// Runs on the element's own UI thread.
static void Theme(wux::FrameworkElement const& element, ThemeTarget& target, Config const& config) noexcept
{
    try
    {
        struct Theming { Theming() { t_theming = true; } ~Theming() { t_theming = false; } } theming;
        DWORD text = config.mode == Mode::Windows ? 0 : config.text;
        if (text == 0)
        {
            if (target.changed) { element.RequestedTheme(target.original); target.changed = false; }
            return;
        }
        if (!target.changed) { target.original = element.RequestedTheme(); target.changed = true; }
        element.RequestedTheme(text == 1 ? wux::ElementTheme::Dark : wux::ElementTheme::Light);
    }
    catch (...) {}
}

// From any thread: queue the repaint of every tracked element on its UI thread.
static void Repaint(bool clockOnly = false) noexcept
{
    try
    {
        std::vector<std::pair<InstanceHandle, wux::FrameworkElement>> alive;
        {
            std::lock_guard guard(g_lock);
            for (auto it = g_targets.begin(); it != g_targets.end();)
            {
                auto element = it->second.element.get();
                if (!element) { it = g_targets.erase(it); continue; }
                Kind kind = it->second.kind;
                bool clock = kind == Kind::Time || kind == Kind::Date;
                if (!clockOnly || (clock && ClockText(kind, g_config.clock) != it->second.text)) alive.emplace_back(it->first, element);
                ++it;
            }
        }
        std::vector<std::pair<InstanceHandle, wux::FrameworkElement>> roots;
        if (!clockOnly)
        {
            std::lock_guard guard(g_lock);
            for (auto it = g_themes.begin(); it != g_themes.end();)
            {
                if (auto element = it->second.element.get()) { roots.emplace_back(it->first, element); ++it; }
                else it = g_themes.erase(it);
            }
        }
        for (auto& [handle, element] : roots)
        {
            auto key = handle;
            auto root = element;
            root.Dispatcher().RunAsync(winrt::Windows::UI::Core::CoreDispatcherPriority::Normal, [key, root]() noexcept
            {
                std::lock_guard guard(g_lock);
                auto found = g_themes.find(key);
                if (found != g_themes.end()) Theme(root, found->second, g_config);
            });
        }
        for (auto& [handle, element] : alive)
        {
            auto key = handle;
            auto rectangle = element;
            rectangle.Dispatcher().RunAsync(winrt::Windows::UI::Core::CoreDispatcherPriority::Normal, [key, rectangle]() noexcept
            {
                std::lock_guard guard(g_lock);
                auto found = g_targets.find(key);
                if (found != g_targets.end()) Paint(rectangle, found->second, g_config);
            });
        }
    }
    catch (...) {}
}

static bool InsideTaskbarBackground(InstanceHandle handle)
{
    for (int depth = 0; depth < 6; depth++)
    {
        auto found = g_tree.find(handle);
        if (found == g_tree.end()) return false;
        auto const& type = found->second.first;
        // The second names are the fallback for builds that rearrange the tree.
        if (type == L"Taskbar.TaskbarBackground" || type == L"Taskbar.TaskbarFrame" ||
            (type.size() > 18 && type.compare(type.size() - 18, 18, L".TaskbarBackground") == 0)) return true;
        handle = found->second.second;
    }
    return false;
}

static bool InsideType(InstanceHandle handle, const wchar_t* wanted)
{
    for (int depth = 0; depth < 8; depth++)
    {
        auto found = g_tree.find(handle);
        if (found == g_tree.end()) return false;
        if (found->second.first == wanted) return true;
        handle = found->second.second;
    }
    return false;
}

// Which elements Opsis knows how to change. False: leave the element alone.
static bool Classify(std::wstring const& type, std::wstring const& name, InstanceHandle parent, Target& target)
{
    static constexpr wchar_t Border[] = L"Windows.UI.Xaml.Controls.Border";
    static constexpr wchar_t Grid[] = L"Windows.UI.Xaml.Controls.Grid";
    auto hidden = [&target](DWORD bit) { target.kind = Kind::Hidden; target.bit = bit; return true; };
    if (g_start)
    {
        if (type == Border && (name == L"AcrylicBorder" || name == L"AcrylicOverlay")) { target.kind = Kind::StartSurface; return true; }
        // Sections: 1 recommended, 2 all apps, 4 pinned.
        if (type == Grid && (name == L"TopLevelSuggestionsRoot" || name == L"TopLevelSuggestionsListHeader" ||
            name == L"TopLevelSuggestionsContainer" || name == L"NoTopLevelSuggestionsText")) return hidden(1);
        if ((type == Grid && name == L"AllListHeading") || name == L"AllAppsGrid" || name == L"ShowAllAppsButton") return hidden(2);
        if ((type == Grid && name == L"PinnedListHeaderGrid") || type == L"StartMenu.PinnedList") return hidden(4);
        return false;
    }
    if (type == L"Windows.UI.Xaml.Shapes.Rectangle" && (name == L"BackgroundFill" || name == L"BackgroundStroke"))
    {
        if (!InsideTaskbarBackground(parent)) return false;
        target.kind = name == L"BackgroundFill" ? Kind::TaskbarFill : Kind::TaskbarStroke;
        return true;
    }
    if (type == L"Taskbar.TaskListButtonPanel" && name == L"ExperienceToggleButtonRootPanel") { target.kind = Kind::StartPanel; return true; }
    if (name == L"Icon" && type == L"Microsoft.UI.Xaml.Controls.AnimatedVisualPlayer" && InsideType(parent, L"Taskbar.ExperienceToggleButton"))
    { target.kind = Kind::StartLogo; return true; }
    // Tray: 1 clock and notifications, 2 sound/network/battery, 4 notification area icons.
    if (type == L"SystemTray.OmniButton" && name == L"NotificationCenterButton") return hidden(1);
    if (type == L"SystemTray.OmniButton" && name == L"ControlCenterButton") return hidden(2);
    if (type == L"SystemTray.NotificationAreaIcons" || (type == L"SystemTray.Stack" && name == L"NotifyIconStack")) return hidden(4);
    if (name == L"Icon" && type == L"Windows.UI.Xaml.Controls.Image" && InsideType(parent, L"Taskbar.TaskListButton"))
    { target.kind = Kind::Icon; return true; }
    if (type == L"Windows.UI.Xaml.Controls.TextBlock" && name == L"TimeInnerTextBlock") { target.kind = Kind::Time; return true; }
    if (type == L"Windows.UI.Xaml.Controls.TextBlock" && name == L"DateInnerTextBlock") { target.kind = Kind::Date; return true; }
    return false;
}

// Version 2 of the callback and an agile object: with less, only the empty window root of the thread is reported, not the XAML islands.
class Watcher : public winrt::implements<Watcher, IVisualTreeServiceCallback2, IVisualTreeServiceCallback>
{
public:
    explicit Watcher(winrt::com_ptr<IXamlDiagnostics> diagnostics) : m_diagnostics(std::move(diagnostics)) {}

    HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation relation, VisualElement element, VisualMutationType mutation) noexcept override
    {
        try
        {
            std::lock_guard guard(g_lock);
            if (mutation == Remove)
            {
                g_tree.erase(element.Handle);
                auto gone = g_targets.find(element.Handle);
                if (gone != g_targets.end()) gone->second.detached = true;
                return S_OK;   // the rectangle's weak reference expires by itself
            }
            std::wstring type = element.Type ? element.Type : L"";
            std::wstring name = element.Name ? element.Name : L"";
            g_tree[element.Handle] = { type, relation.Parent };
            if (g_trace) { fwprintf(g_trace, L"%lu\t%llu\t%llu\t%ls\t%ls\n", GetCurrentThreadId(), element.Handle, relation.Parent, type.c_str(), name.c_str()); fflush(g_trace); }
            // FrameRoot: the Start menu sets its own theme there, below its outer frame.
            bool startRoot = g_start && (name == L"FrameRoot" ||
                (type.compare(0, 5, L"Start") == 0 && type.size() > 5 && type.compare(type.size() - 5, 5, L"Frame") == 0));
            if (startRoot || type == L"Taskbar.TaskbarFrame" || type == L"SystemTray.SystemTrayFrame")
            {
                winrt::Windows::Foundation::IInspectable frame;
                if (FAILED(m_diagnostics->GetIInspectableFromHandle(element.Handle, reinterpret_cast<::IInspectable**>(winrt::put_abi(frame))))) return S_OK;
                if (auto root = frame.try_as<wux::FrameworkElement>())
                {
                    ThemeTarget& target = g_themes[element.Handle];
                    target.element = winrt::make_weak(root);
                    Theme(root, target, g_config);
                    if (g_start && !target.watched)
                    {
                        target.watched = true;
                        auto key = element.Handle;
                        root.RegisterPropertyChangedCallback(wux::FrameworkElement::RequestedThemeProperty(), [key](wux::DependencyObject const& sender, wux::DependencyProperty const&) noexcept
                        {
                            if (t_theming) return;
                            try
                            {
                                auto changed = sender.try_as<wux::FrameworkElement>();
                                std::lock_guard guard(g_lock);
                                auto found = g_themes.find(key);
                                if (!changed || found == g_themes.end() || g_config.mode == Mode::Windows) return;
                                found->second.changed = false;
                                Theme(changed, found->second, g_config);
                            }
                            catch (...) {}
                        });
                    }
                    if (g_trace) { fwprintf(g_trace, L"theme %ls %ls asked=%lu requested=%d actual=%d\n", type.c_str(), name.c_str(), g_config.text, static_cast<int>(root.RequestedTheme()), static_cast<int>(root.ActualTheme())); fflush(g_trace); }
                }
                return S_OK;
            }
            Target wanted;
            if (!Classify(type, name, relation.Parent, wanted)) return S_OK;

            winrt::Windows::Foundation::IInspectable object;
            if (FAILED(m_diagnostics->GetIInspectableFromHandle(element.Handle, reinterpret_cast<::IInspectable**>(winrt::put_abi(object))))) return S_OK;
            auto surface = object.try_as<wux::FrameworkElement>();
            if (!surface) return S_OK;
            Target& target = g_targets[element.Handle];
            target.element = winrt::make_weak(surface);
            target.detached = false;
            target.kind = wanted.kind;
            if (wanted.kind == Kind::TaskbarFill) g_hadTaskbar = true;
            target.bit = wanted.bit;
            Paint(surface, target, g_config);   // this callback runs on the element's UI thread
            Report();
        }
        catch (...) {}
        return S_OK;
    }


    HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) noexcept override { return S_OK; }

private:
    winrt::com_ptr<IXamlDiagnostics> m_diagnostics;
};

static DWORD WINAPI Connect(LPVOID) noexcept;

// Explorer sometimes rebuilds the whole taskbar, and the connection made before does not see the new one.
// The sign is that the background found earlier has left the tree and no other took its place.
static void ReconnectIfLost() noexcept
{
    static ULONGLONG since = 0, last = 0;
    static int tries = 0;
    {
        std::lock_guard guard(g_lock);
        if (!g_hadTaskbar) return;
        for (auto const& entry : g_targets)
            if (entry.second.kind == Kind::TaskbarFill && !entry.second.detached && entry.second.element.get()) { since = 0; tries = 0; return; }
    }
    ULONGLONG now = GetTickCount64();
    if (since == 0) { since = now; return; }
    if (now - since < 1500 || now - last < 5000 || tries >= 6) return;
    last = now; tries++;
    if (HANDLE thread = CreateThread(nullptr, 0, Connect, nullptr, 0, nullptr)) CloseHandle(thread);
}

// Follows the settings and the life of the owning Opsis process.
static DWORD WINAPI Worker(LPVOID parameter) noexcept
{
    try
    {
        winrt::com_ptr<IXamlDiagnostics> diagnostics;
        diagnostics.attach(static_cast<IXamlDiagnostics*>(parameter));
        static LONG follower = 0;
        bool first = InterlockedCompareExchange(&follower, 1, 0) == 0;
        // Created before the settings are read, so that no change can fall between the two.
        HANDLE changed = first ? CreateEventW(nullptr, FALSE, FALSE, ChangedEvent) : nullptr;
        if (first && !changed) return 1;
        {
            std::lock_guard guard(g_lock);
            g_config = ReadConfig();
            if (!g_trace) OpenTrace();
        }
        auto service = diagnostics.as<IVisualTreeService3>();
        auto watcher = winrt::make<Watcher>(diagnostics);
        // Must not run on the thread that called SetSite, or Explorer's UI thread deadlocks.
        HRESULT advised = service->AdviseVisualTreeChange(watcher.as<IVisualTreeServiceCallback>().get());
        if (g_trace) { fwprintf(g_trace, L"advise 0x%08X\n", advised); fflush(g_trace); }
        Report();
        if (!first) return SUCCEEDED(advised) ? 0 : 1;
        if (g_start)
        {
            DWORD beat = ReadValue(L"Beat");
            ULONGLONG seen = GetTickCount64();
            Config shown = g_config;
            for (;;)
            {
                Sleep(250);
                DWORD now = ReadValue(L"Beat");
                if (now != beat) { beat = now; seen = GetTickCount64(); }
                Config next = ReadConfig();
                if (GetTickCount64() - seen > 3000) next = Config{};   // Opsis is gone: back to Windows
                if (!next.SameLook(shown))
                {
                    shown = next;
                    { std::lock_guard guard(g_lock); g_config = next; }
                    Repaint();
                }
                else if (next.clock != 0) Repaint(true);
                Report();
            }
        }
        for (;;)
        {
            DWORD ownerId, clock;
            { std::lock_guard guard(g_lock); ownerId = g_config.owner; clock = g_config.clock; }
            HANDLE owner = ownerId ? OpenProcess(SYNCHRONIZE, FALSE, ownerId) : nullptr;
            if (!owner)
            {
                { std::lock_guard guard(g_lock); g_config = Config{}; }
                Repaint();
            }
            HANDLE handles[2] = { changed, owner };
            // With an own clock format the text is written again as the time passes; a lost taskbar is looked for too.
            DWORD result = WaitForMultipleObjects(owner ? 2 : 1, handles, FALSE, !owner ? INFINITE : clock != 0 ? 500 : 1500);
            if (owner) CloseHandle(owner);
            if (result == WAIT_FAILED) return 1;
            if (result == WAIT_TIMEOUT) { if (clock != 0) Repaint(true); ReconnectIfLost(); continue; }
            Config next = ReadConfig();
            if (result == WAIT_OBJECT_0 + 1) next = Config{};   // Opsis is gone: back to Windows
            { std::lock_guard guard(g_lock); g_config = next; }
            Repaint();
            Report();
        }
    }
    catch (...) { return 1; }
}

class Tap : public winrt::implements<Tap, IObjectWithSite, winrt::non_agile>
{
public:
    HRESULT STDMETHODCALLTYPE SetSite(IUnknown* site) noexcept override
    {
        try
        {
            if (site)   // once per XAML UI thread of Explorer
            {
                m_site.copy_from(site);
                auto diagnostics = m_site.as<IXamlDiagnostics>();
                HANDLE thread = CreateThread(nullptr, 0, Worker, diagnostics.detach(), 0, nullptr);
                if (thread) CloseHandle(thread);
            }
        }
        catch (...) { return E_FAIL; }
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetSite(REFIID iid, void** site) noexcept override
    {
        return m_site ? m_site->QueryInterface(iid, site) : E_FAIL;
    }

private:
    winrt::com_ptr<IUnknown> m_site;
};

class Factory : public winrt::implements<Factory, IClassFactory, winrt::non_agile>
{
public:
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** object) noexcept override
    {
        if (!object) return E_POINTER;
        *object = nullptr;
        if (outer) return CLASS_E_NOAGGREGATION;
        try { return winrt::make<Tap>()->QueryInterface(iid, object); }
        catch (...) { return E_FAIL; }
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL) noexcept override { return S_OK; }
};

// Runs inside Explorer: the diagnostics connection is made from the process that owns the taskbar.
static DWORD WINAPI Connect(LPVOID) noexcept
{
    try
    {
        HMODULE self = nullptr;
        if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN | GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(&Connect), &self)) return 1;
        wchar_t path[MAX_PATH]{};
        DWORD length = GetModuleFileNameW(self, path, MAX_PATH);
        if (!length || length >= MAX_PATH) return 1;
        HMODULE xaml = LoadLibraryExW(L"Windows.UI.Xaml.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!xaml) return 1;
        auto initialize = reinterpret_cast<decltype(&InitializeXamlDiagnosticsEx)>(GetProcAddress(xaml, "InitializeXamlDiagnosticsEx"));
        if (!initialize) return 1;
        HRESULT result = E_FAIL;
        int number = 1;
        for (; number <= 32; number++)
        {
            std::wstring name = L"VisualDiagConnection" + std::to_wstring(number);
            result = initialize(name.c_str(), GetCurrentProcessId(), L"", path, CLSID_OpsisShellTap, nullptr);
            if (result != HRESULT_FROM_WIN32(ERROR_NOT_FOUND)) break;   // that number belongs to someone else
        }
        wchar_t answer[64]{};
        int written = swprintf_s(answer, L"%d=%08X", number, static_cast<unsigned>(result));
        if (g_start) Answer(L"Connected", SUCCEEDED(result) ? 1 : 2);
        else if (written > 0) RegSetKeyValueW(HKEY_CURRENT_USER, SettingsKey, L"Connections", REG_SZ, answer, static_cast<DWORD>((written + 1) * sizeof(wchar_t)));
        return SUCCEEDED(result) ? 0 : 1;
    }
    catch (...) { return 1; }
}

// In the Start menu process: find the menu's window, which carries the settings.
static BOOL CALLBACK FindStartWindow(HWND window, LPARAM) noexcept
{
    wchar_t name[64]{};
    if (GetClassNameW(window, name, 64) && wcscmp(name, L"Windows.UI.Core.CoreWindow") == 0) { g_window = window; return FALSE; }
    return TRUE;
}

static void DetectHost() noexcept
{
    wchar_t path[MAX_PATH]{};
    DWORD length = GetModuleFileNameW(nullptr, path, MAX_PATH);
    if (!length || length >= MAX_PATH) return;
    const wchar_t* file = wcsrchr(path, L'\\');
    if (!file || _wcsicmp(file + 1, L"StartMenuExperienceHost.exe") != 0) return;
    EnumThreadWindows(GetCurrentThreadId(), FindStartWindow, 0);
    g_start = g_window != nullptr;
}

// Opsis places this hook on the taskbar thread only to get the module into Explorer, then removes it.
extern "C" __declspec(dllexport) LRESULT CALLBACK OpsisShellHook(int code, WPARAM wParam, LPARAM lParam) noexcept
{
    static LONG started = 0;
    if (InterlockedCompareExchange(&started, 1, 0) == 0)
    {
        DetectHost();
        Connect(nullptr);   // on the taskbar's own UI thread: from any other thread only part of the tree is seen
    }
    return CallNextHookEx(nullptr, code, wParam, lParam);
}

_Use_decl_annotations_ STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** object)
{
    if (!object) return E_POINTER;
    *object = nullptr;
    if (!IsEqualCLSID(clsid, CLSID_OpsisShellTap)) return CLASS_E_CLASSNOTAVAILABLE;
    // Code of this module runs on Explorer threads until Explorer ends: it must never be unloaded under them.
    HMODULE pinned = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN | GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, reinterpret_cast<LPCWSTR>(&DllGetClassObject), &pinned);
    try { return winrt::make<Factory>()->QueryInterface(iid, object); }
    catch (...) { return E_FAIL; }
}

// The worker thread lives as long as Explorer: the module must stay loaded.
__control_entrypoint(DllExport) STDAPI DllCanUnloadNow() { return S_FALSE; }
