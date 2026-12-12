namespace MouseAutomator.Platform.Windows.Input;

/// <summary>虚拟键码与键名的映射，供钩子录制使用。</summary>
public static class KeyNames
{
    public static string FromVirtualKey(int vk)
    {
        if (vk >= 'A' && vk <= 'Z')
        {
            return ((char)vk).ToString();
        }

        if (vk >= '0' && vk <= '9')
        {
            return ((char)vk).ToString();
        }

        // F1–F24 是很常见的快捷键，映射成可读名；未映射时会显示成 VK_116 这种不可读文本。
        if (vk >= 0x70 && vk <= 0x87)
        {
            return $"F{vk - 0x70 + 1}";
        }

        return vk switch
        {
            0x11 => "Ctrl",
            0x10 => "Shift",
            0x12 => "Alt",

            // 低级键盘钩子（WH_KEYBOARD_LL）上报的 Ctrl/Shift/Alt 是**左右分开**的虚拟键码
            // （0xA0–0xA5），不是 0x10/0x11/0x12。只映射通用码会让修饰键变成 "VK_162"，
            // 于是 _heldModifiers 永远是空的，Ctrl+Shift+R 这类组合键全部匹配不上。
            0xA0 or 0xA1 => "Shift",
            0xA2 or 0xA3 => "Ctrl",
            0xA4 or 0xA5 => "Alt",
            0x5B or 0x5C => "Win",

            0x0D => "Enter",
            0x1B => "Esc",
            0x20 => "Space",
            0x09 => "Tab",
            0x08 => "Backspace",
            0x2E => "Delete",
            0x26 => "Up",
            0x28 => "Down",
            0x25 => "Left",
            0x27 => "Right",
            0x2D => "Insert",
            0x24 => "Home",
            0x23 => "End",
            0x21 => "PageUp",
            0x22 => "PageDown",
            _ => $"VK_{vk}",
        };
    }
}
