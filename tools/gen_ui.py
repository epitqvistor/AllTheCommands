"""Writes the window's .ui files, one set per window width (src/Client/Ui/WindowLayout.cs has the same widths).

    python tools/gen_ui.py

Stock 3.29 controls only, unique sibling ids, no max_length on TextBox (3.29 rejects it), no margin on a Picture inside
a StackLayout. Lists and combo boxes are made at runtime inside the *_host frames. A caption that does not fit its
button wraps onto a second line: allow about 14 units a character plus 24.
"""
from pathlib import Path

DIR = Path(__file__).resolve().parent.parent / 'client/Metadata/UI/Mods/all-the-commands'
ROW = 36                      # Theme.RowHeight
WINDOW_H, TABS_H, TAB_H = 1440, 1288, 1224

# window, source column, preview column, command list: the rest of each tab goes to the middle / the details
LAYOUTS = {'': (2400, 560, 746, 640), 'Compact': (1960, 440, 606, 560)}

GOLD, CAPTION, CAPTION2 = 'rgb( 226, 190, 126 )', 'rgb( 208, 136, 96 )', 'rgb( 206, 180, 136 )'
TEXT, MUTED, BRIGHT = 'rgb( 232, 225, 210 )', 'rgb( 182, 171, 150 )', 'rgb( 244, 239, 228 )'
WINDOW = 'argb( 255, 12, 12, 14 )'
PAGE = 'argb( 255, 20, 19, 21 )'
CARD = 'argb( 255, 34, 31, 30 )'
WELL = 'argb( 255, 13, 13, 15 )'
EDGE, WELL_EDGE, BUTTON_EDGE = 'rgb( 124, 98, 64 )', 'rgb( 84, 70, 52 )', 'rgb( 136, 110, 76 )'
SMALL, SMALLSC, NORMAL, NORMALSC, LARGESC = ('Fonts.SmallNormal', 'Fonts.SmallNormalSC', 'Fonts.Normal',
                                             'Fonts.NormalSC', 'Fonts.LargeSC')

out, ind = [], 0


def w(s=''):
    out.append('\t' * ind + s if s else '')


class block:
    """with block(...): a control with children; block(...).leaf() for one without."""

    def __init__(self, kind, id, x, y, wd, h, *extra, hidden=False):
        global ind
        w()
        w(f'begin {kind}')
        ind += 1
        for line in (f'id = {id};', f'location = {x}, {y};', f'size = {wd}, {h};'):
            w(line)
        if hidden:
            w('visible = false;')
        for line in extra:
            w(line)

    def __enter__(self):
        return self

    def __exit__(self, *_):
        global ind
        ind -= 1
        w('end')

    def leaf(self):
        self.__exit__()


def label(id, x, y, wd, h, text='', font=SMALLSC, colour=CAPTION2, align='MiddleLeft', outline=False, passive=False, hidden=False):
    extra = ['auto_size = false;', f'text_align = {align};', f'font = {font};', f'foreground_colour = {colour};']
    if outline:
        extra.append('outline_colour = rgb( 0, 0, 0 );')
    if passive:
        extra.append('mouse_enabled = false;')
    block('Label', id, x, y, wd, h, *extra, f'text = "{text}";', hidden=hidden).leaf()


def frame(id, x, y, wd, h, bg=None, edge=None, hidden=False, mouse=None):
    extra = []
    if mouse is not None:
        extra.append(f'mouse_enabled = {mouse};')
    if bg:
        extra.append(f'background_colour = {bg};')
    if edge:
        extra.append(f'pixel_border_colour = {edge};')
    return block('Frame', id, x, y, wd, h, *extra, hidden=hidden)


def card(id, x, y, wd, h):
    return frame(id, x, y, wd, h, CARD, EDGE)


def listbox(id, x, y, wd, rows):
    """A well with a list host of exactly that many rows (the code gives the list the same size)."""
    with frame(f'{id}_panel', x, y, wd, rows * ROW + 4, WELL, WELL_EDGE):
        frame(f'{id}_host', 0, 2, wd, rows * ROW).leaf()


def divider(id, x, y, wd):
    block('Frame', id, x, y, wd, 8, 'background = "Art/2DArt/UIImages/InGame/Divider", stretch;').leaf()


def push(id, x, y, wd, h, bg, edge, hidden=False):
    return block('BasicButton', id, x, y, wd, h, 'mouse_enabled = true;', f'background_colour = {bg};',
                 f'pixel_border_colour = {edge};', hidden=hidden)


def button(id, x, y, wd, h, text, primary=False, font=SMALLSC):
    bg, edge, colour = (('argb( 255, 96, 46, 22 )', 'rgb( 214, 158, 92 )', 'rgb( 255, 236, 200 )') if primary
                        else ('argb( 255, 52, 45, 40 )', BUTTON_EDGE, 'rgb( 230, 216, 186 )'))
    with push(id, x, y, wd, h, bg, edge):
        label(id.replace('_button', '_label'), 0, 0, wd, h, text, font, colour, 'MiddleCentre', passive=True)


def picker(id, prefix, x, y, wd, h, text):
    """A button that opens a list: its value and an arrow."""
    with push(id, x, y, wd, h, WELL, BUTTON_EDGE):
        label(f'{prefix}_value', 10, 0, wd - 44, h, text, NORMAL, BRIGHT, passive=True)
        label(f'{prefix}_arrow', wd - 32, 0, 26, h, 'v', colour=GOLD, align='MiddleCentre', passive=True)


def textbox(id, x, y, wd, h, hidden=False):
    # A TextBox (and a ComboBox) clips its own border away where its edge falls between two pixels, so the same border
    # is drawn on a frame behind it. Code that hides a box on its own hides its _edge too.
    frame(f'{id}_edge', x, y, wd, h, WELL, BUTTON_EDGE, hidden=hidden, mouse='false').leaf()
    block('TextBox', id, x, y, wd, h, 'font = Fonts[ "TextBox" ].Normal;', 'caret_colour = Colours.White;',
          f'foreground_colour = {BRIGHT};', f'background_colour = {WELL};', f'pixel_border_colour = {BUTTON_EDGE};',
          'text = "";', hidden=hidden).leaf()


def combo_host(id, x, y, wd, h=36, hidden=False):
    """Where the code makes a ComboBox of exactly this size; the border is the one the ComboBox draws (see textbox)."""
    frame(id, x, y, wd, h, None, 'rgb( 136, 98, 59 )', hidden=hidden).leaf()


def popup(id, x, y, wd, h):
    return frame(id, x, y, wd, h, 'argb( 255, 18, 17, 19 )', 'rgb( 190, 148, 92 )', hidden=True, mouse='true')


def row_of(x, wd, n, gap=8):
    """n equal columns over wd units: their (x, width)s."""
    each = (wd - gap * (n - 1)) // n
    return [(x + i * (each + gap), each) for i in range(n)]


def save(name, about):
    text = f'// All The Commands - {about}\n// Generated by tools/gen_ui.py: edit that, not this file.\n\n<DEFINITIONS>\n'
    (DIR / name).write_bytes((text + '\n'.join(out) + '\n').replace('\n', '\r\n').encode('ascii'))
    out.clear()


def panel(W, suffix):
    """The window: header, tab host, footer; sized by its contents, so the StackLayout's children take no location."""
    inner = W - 36

    def stacked(id, wd, h, *extra):
        global ind
        w()
        w('begin Frame')
        ind += 1
        for line in (f'id = {id};', f'size = {wd}, {h};', *extra):
            w(line)

    def end():
        global ind
        ind -= 1
        w('end')

    global ind
    w()
    w('begin Frame')
    ind += 1
    for line in ('id = all_the_commands_panel;', 'aspect_mode = scaley;', f'size = {W}, {WINDOW_H};',
                 f'min_size = {W}, {WINDOW_H};', 'auto_size = false, true;', 'float = centre;', 'y = 40;', 'visible = true;',
                 'mouse_enabled = true;', 'propagate_properties = false;', f'background_colour = {WINDOW};',
                 'pixel_border_colour = rgb( 150, 116, 72 );'):
        w(line)
    w()
    w('begin StackLayout')
    ind += 1
    for line in ('id = body;', 'auto_size = true, true;', 'margin = 18, 12, 18, 12;', 'float = centre;'):
        w(line)
    stacked('header_bar', inner, 66)
    label('title_label', 4, 2, 760, 36, 'All The Commands', LARGESC, GOLD, outline=True)
    label('subtitle_label', 6, 38, 760, 22, 'LocalExile Extension  -  powered by LECE', colour=MUTED)
    block('BasicButton', 'close_button', inner - 42, 10, 40, 40, 'mouse_enabled = true;',
          'background = "Art/2DArt/UIImages/Common/ButtonCloseNormal", stretch;').leaf()
    end()
    stacked('header_divider', inner - 20, 8, 'float = centre;',
            'background = "Art/2DArt/UIImages/InGame/Divider", stretch;', 'margin = 0, 2, 0, 10;')
    end()
    stacked('tabs_host', inner, TABS_H, f'background_colour = {PAGE};', f'pixel_border_colour = {EDGE};')
    end()
    stacked('footer_bar', inner, 34, 'margin = 0, 8, 0, 0;')
    status = inner - 600
    label('status_label', 4, 0, status, 34, 'Connecting to the server...', SMALL, MUTED)
    label('author_label', status + 10, 0, 276, 34, 'Author: epitqvist', colour=CAPTION2, align='MiddleCentre')
    label('hotkey_hint_label', inner - 304, 0, 300, 34, 'F8 - show or hide', colour=MUTED, align='MiddleRight')
    end()
    end()
    w()
    w("// The window's own hover tooltip (PanelTooltip.cs), last so it draws over the tabs. Code sizes, moves and fills it;")
    w('// it never takes the mouse, or hovering it would hide it.')
    with frame('atc_tooltip', 0, 0, 720, 60, 'argb( 255, 14, 13, 15 )', 'rgb( 190, 148, 92 )', hidden=True, mouse='false'):
        label('tooltip_title', 12, 12, 696, 34, '', NORMALSC, GOLD, passive=True)
        for i in range(24):
            label(f'tooltip_line_{i}', 12, 46 + 26 * i, 696, 26, '', SMALL, TEXT, passive=True, hidden=True)
    end()
    save(f'Panel{suffix}.ui', 'main window chrome (header, tab host, status bar). Tabs are made at runtime inside tabs_host.')


def tab_root(id, wd):
    return block('Frame', id, 6, 6, wd, TAB_H, 'mouse_enabled = true;', 'propagate_properties = false;')


def gm_tab(W, LW, suffix):
    R = W - 70
    with tab_root('gm_tab_root', R):
        with frame('toolbar', 0, 0, R, 68):
            label('search_caption', 2, 0, 400, 24, 'Search commands')
            textbox('search_box', 0, 26, 460, 40)
            button('clear_search_button', 470, 26, 110, 40, 'Clear')
            label('category_caption', 602, 0, 380, 24, 'Category')
            picker('category_button', 'category', 600, 26, 380, 40, 'All categories')
            label('result_count_label', R - 600, 26, 600, 40, '', SMALL, MUTED, 'MiddleRight')
        with frame('list_panel', 0, 80, LW, 1144, WELL, EDGE):
            frame('list_host', 8, 14, LW - 16, 31 * ROW).leaf()
        D = R - LW - 14
        with card('detail_panel', LW + 14, 80, D, 1144):
            I = D - 48                  # WindowLayout.DetailWidth
            (lx, C), (rx, _) = row_of(24, I, 2, 24)  # C: WindowLayout.ParamWidth
            label('detail_category', 24, 16, I, 26, colour=CAPTION)
            label('detail_title', 24, 44, I, 44, 'Choose a command', LARGESC, GOLD, outline=True)
            label('detail_usage', 24, 92, I, 28, '', SMALL, MUTED)
            divider('detail_divider', 24, 130, I)
            for i in range(3):
                label(f'desc_line_{i}', 24, 146 + 34 * i, I, 34, '', NORMAL, TEXT)
            label('params_caption', lx, 264, C, 26, colour=CAPTION)
            for i in range(6):
                with frame(f'param_row_{i}', lx, 298 + 76 * i, C, 66):
                    label(f'param_label_{i}', 0, 0, C // 2, 26, 'Parameter')
                    label(f'param_hint_{i}', C // 2, 0, C // 2, 26, '', SMALL, MUTED, 'MiddleRight')
                    textbox(f'param_input_{i}', 0, 30, C, 36)
                    combo_host(f'param_choice_host_{i}', 0, 30, C, hidden=True)
            label('rolls_caption', lx, 374, C, 26, colour=CAPTION)
            one = C - 96                # WindowLayout.RollOneBoxLabelWidth
            for i in range(10):
                with frame(f'roll_row_{i}', lx, 404 + 40 * i, C, 36, hidden=True):
                    label(f'roll_label_{i}', 0, 0, one, 36, '', SMALL, TEXT)
                    label(f'roll_full_{i}', 0, 0, C, 36, '', SMALL, MUTED, hidden=True)
                    with push(f'roll_pick_{i}', 0, 0, one, 36, WELL, BUTTON_EDGE, hidden=True):
                        label(f'roll_pick_text_{i}', 8, 0, one - 34, 36, '', SMALL, BRIGHT, passive=True)
                        label(f'roll_pick_arrow_{i}', one - 26, 0, 22, 36, '>', align='MiddleCentre', colour=GOLD, passive=True)
                    textbox(f'roll_value_{i}_0', C - 184, 0, 90, 36, hidden=True)
                    textbox(f'roll_value_{i}_1', C - 90, 0, 90, 36, hidden=True)
            label('suggestions_caption', rx, 264, C, 26, colour=CAPTION, hidden=True)
            textbox('suggestions_search', rx, 294, C, 40, hidden=True)
            combo_host('suggestions_source_host', rx, 340, C, hidden=True)
            with frame('suggestions_panel', rx, 384, C, 20 * ROW + 12, WELL, WELL_EDGE, hidden=True):
                frame('suggestions_host', 4, 6, C - 8, 20 * ROW).leaf()
            button('execute_button', lx, 820, 320, 56, 'Execute', True, NORMALSC)
            # Beside the last parameters: they and the note never show together.
            for i in range(5):
                label(f'warning_line_{i}', lx, 528 + 28 * i, C, 28, '', SMALL, 'rgb( 236, 188, 104 )')
            label('preview_caption', 24, 374, I, 26, colour=CAPTION, hidden=True)
            with frame('preview_panel', 24, 404, I, 400, WELL, WELL_EDGE, hidden=True):
                for i in range(14):
                    label(f'preview_line_{i}', 8, 4 + 28 * i, I - 16, 28, '', SMALL, TEXT)
            label('result_label', lx, 886, C, 44, '', SMALL, MUTED)
        # Tall enough for every category and the root's last child, so it draws over the panels below it.
        with popup('category_popup', 600, 68, 380, 17 * ROW + 10):
            frame('category_popup_host', 0, 5, 380, 17 * ROW).leaf()
    save(f'GmCommandsTab{suffix}.ui', 'GM Commands tab layout.')


def item_tab(W, S, P, suffix):
    R = W - 70
    M = R - S - P - 24
    with tab_root('fb_tab_root', R):
        with frame('toolbar', 0, 0, R, 44):
            # Free mode: any modifier on any item, any number of them, any value (the server skips the rules).
            button('free_button', 0, 0, 170, 44, 'Free: off')
            host, name = (470, 440) if R > 2000 else (310, 260)
            x = 190
            label('preset_caption', x, 0, 92, 44, 'Preset', colour=GOLD)
            x += 100
            combo_host('preset_host', x, 4, host)
            x += host + 10
            textbox('preset_name_box', x, 2, name, 40)
            x += name + 10
            for id, text, wd in (('save', 'Save', 100), ('load', 'Load', 100), ('delete', 'Delete', 110), ('copy', 'Copy', 100)):
                button(f'preset_{id}_button', x, 0, wd, 44, text)
                x += wd + 6
            label('code_caption', R - 550, 0, 150, 44, 'Item code', colour=GOLD, align='MiddleRight')
            # Item codes: Import puts the clipboard's code(s) on the item or into the inventory, Export copies the item as
            # a code, Edit loads the item held on the cursor (Generate then replaces it).
            button('code_import_button', R - 390, 0, 130, 44, 'Import')
            button('code_export_button', R - 254, 0, 130, 44, 'Export')
            button('code_held_button', R - 118, 0, 118, 44, 'Edit')
        with card('source_panel', 0, 56, S, 1168):
            I = S - 24                  # WindowLayout.SourceWidth
            label('source_title', 12, 10, I, 32, '1. CHOOSE A UNIQUE', NORMALSC, GOLD, outline=True)
            for (x, wd), id, text in zip(row_of(12, I, 2), ('unique', 'base'), ('Unique items', 'Item bases')):
                button(f'mode_{id}_button', x, 50, wd, 40, text)
            textbox('source_search_box', 12, 100, I - 118, 40)
            button('source_clear_button', S - 122, 100, 110, 40, 'Clear')
            # A native ComboBox drops down only a few rows, so this button opens class_popup instead.
            picker('source_class_button', 'source_class', 12, 150, I, 40, 'All item classes')
            button('source_toggle_button', 12, 200, 250, 36, 'Foulborn: only')
            label('source_count_label', 270, 200, S - 282, 36, '', SMALL, MUTED, 'MiddleRight')
            listbox('source_list', 6, 246, S - 12, 24)
            button('source_prev_button', 12, 1122, 80, 36, '<')
            label('source_page_label', 100, 1122, S - 200, 36, '', SMALL, MUTED, 'MiddleCentre')
            button('source_next_button', S - 92, 1122, 80, 36, '>')
        with card('browser_panel', S + 12, 56, M, 640):
            halves = row_of(12, M - 24, 2)
            (lx, half), (rx, _) = halves  # half: WindowLayout.FilterWidth
            label('browser_title', 12, 10, 330, 32, '2. ADD MODIFIERS', NORMALSC, GOLD, outline=True)
            label('browser_hint', 350, 10, M - 362, 32, '', SMALL, MUTED, 'MiddleRight')
            combo_host('pool_host', lx, 50, half)
            combo_host('side_host', rx, 50, half)
            combo_host('tag_host', lx, 94, half)
            textbox('browser_search_box', rx, 94, half, 36)
            listbox('browser_list', 6, 140, M - 12, 12)
            button('browser_prev_button', 12, 586, 64, 42, '<')
            label('browser_page_label', 84, 586, 260, 42, '', SMALL, MUTED, 'MiddleCentre')
            button('browser_next_button', 352, 586, 64, 42, '>')
            button('browser_add_button', M - 312, 586, 300, 42, 'Add to item', True)
        with card('editor_panel', S + 12, 708, M, 516):
            label('editor_title', 12, 10, 330, 36, '3. EDIT MODIFIERS', NORMALSC, GOLD, outline=True)
            button('editor_allmax_button', M - 396, 10, 122, 36, 'Max all')
            button('editor_allrand_button', M - 266, 10, 132, 36, 'Roll all')
            button('editor_clear_button', M - 126, 10, 114, 36, 'Clear')
            listbox('editor_list', 6, 54, M - 12, 8)
            label('editor_range_label', 12, 352, M - 24, 30, 'Select a modifier to edit its values', SMALL, MUTED)
            textbox('editor_values_box', 12, 390, M - 496, 46)
            for i, (id, text) in enumerate((('min', 'Min'), ('max', 'Max'), ('random', 'Roll'))):
                button(f'editor_{id}_button', M - 476 + 108 * i, 390, 100, 46, text)
            button('editor_set_button', M - 152, 390, 140, 46, 'Set', True)
            for (x, wd), id, text in zip(row_of(12, M - 24, 4), ('remove', 'fracture', 'empower', 'info'),
                                         ('Remove', 'Fracture', 'Empower', 'Details')):
                button(f'editor_{id}_button', x, 450, wd, 46, text)
        with card('preview_panel', R - P, 56, P, 1168):
            I = P - 24                  # WindowLayout.PreviewWidth
            (lx, half), (rx, _) = row_of(12, I, 2)
            label('preview_title', 12, 10, I, 32, '4. PREVIEW', NORMALSC, GOLD, outline=True)
            with frame('preview_header', 12, 48, I, 84, 'argb( 255, 44, 22, 10 )', 'rgb( 176, 110, 56 )'):
                label('preview_name', 0, 6, I, 40, '', LARGESC, 'rgb( 214, 128, 62 )', 'MiddleCentre', outline=True)
                label('preview_base', 0, 46, I, 32, '', NORMAL, 'rgb( 214, 128, 62 )', 'MiddleCentre')
            label('preview_props', 12, 138, I, 30, '', SMALL, 'rgb( 170, 170, 170 )', 'MiddleCentre')
            label('preview_flags', 12, 168, I, 30, '', SMALLSC, 'rgb( 218, 130, 226 )', 'MiddleCentre')
            divider('preview_divider', 30, 202, P - 60)
            listbox('preview_list', 6, 216, P - 12, 15)    # ItemPreviewPanel.ListRows
            label('custom_caption', 12, 763, I, 26, 'Type a modifier, e.g. +90 to maximum Life', SMALL, MUTED)
            textbox('custom_box', 12, 792, I - 200, 40)
            button('custom_add_button', P - 204, 792, 92, 40, 'Add')
            button('custom_paste_button', P - 104, 792, 92, 40, 'Paste')
            label('preview_status', 12, 838, I, 34, '', SMALL, MUTED)
            label('ilvl_caption', 12, 880, 146, 40, 'Item level', colour=GOLD)
            textbox('ilvl_box', 158, 880, 80, 40)
            label('quality_caption', 254, 880, 112, 40, 'Quality', colour=GOLD)
            textbox('quality_box', 366, 880, 70, 40)
            button('apply_props_button', 446, 880, P - 458, 40, 'Apply')
            # Rarity (base items) and the Volatile Vaal Orb (uniques) share a place: only one of them is shown.
            combo_host('rarity_host', lx, 935, half)
            button('volatile_button', lx, 932, half, 42, 'Volatile: off')
            button('corrupt_button', rx, 932, half, 42, 'Corrupted: no')
            # Free mode only: the item's Vestigial and Foulborn flags, set by hand.
            button('vestigial_button', lx, 984, half, 42, 'Vestigial: no')
            button('foulborn_button', rx, 984, half, 42, 'Foulborn: auto')
            button('reset_button', lx, 1036, half, 42, 'Reset')
            button('preview_refresh_button', rx, 1036, half, 42, 'Refresh')
            button('generate_button', 12, 1092, I, 64, 'GENERATE ITEM', True, NORMALSC)
        # Every item class at once, in four columns; the root's last child, so it draws over the panels. The code sizes
        # it to the rows it shows.
        with popup('class_popup', 12, 250, 1210, 16 * ROW + 10):
            for i in range(4):
                frame(f'class_popup_host_{i}', 5 + i * 300, 5, 300, 16 * ROW).leaf()
    save(f'FoulbornTab{suffix}.ui', 'Item Creator tab layout.')


def list_row(name, font):
    with block('Frame', 'row_root', 0, 0, 400, ROW, 'propagate_properties = false;'):
        with block('BasicButton', 'row_button', 0, 0, 400, ROW, 'mouse_enabled = true;', 'background_colour = argb( 0, 0, 0, 0 );'):
            frame('row_stripe', 0, 0, 400, ROW, 'argb( 255, 34, 33, 36 )', hidden=True, mouse='false').leaf()
            frame('row_highlight', 0, 1, 400, ROW - 2, 'argb( 255, 110, 58, 28 )', 'rgb( 224, 164, 94 )', hidden=True, mouse='false').leaf()
            label('row_label', 8, 0, 390, ROW, '', font, TEXT, passive=True)
    save(name, "one row of a ScrollingList, loaded once per row into the row's own frame (a Label made in code has no font\n"
         "// and draws nothing). row_button takes the click; it is not the root, which is merged into the window, so code could not find it.")


for suffix, (window, source, preview, commands) in LAYOUTS.items():
    panel(window, suffix)
    gm_tab(window, commands, suffix)
    item_tab(window, source, preview, suffix)
list_row('ListRow.ui', NORMAL)
list_row('ListRowSmall.ui', SMALL)
