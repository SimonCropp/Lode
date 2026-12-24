/*
 * The boundary between Lode's managed side and the renderer for a platform, which on macOS is
 * liblode_ui.dylib, built from native/swift.
 *
 * The managed side lays the whole window out and says what to draw: rectangles, text, symbols and
 * file icons, each with where it goes. The renderer draws them and reports what the user did, in
 * the same coordinates: points, from the top left of the window's content. Nothing here knows what
 * a tab or a file is, so a change to the window is a change to managed code, tested on any
 * platform, and this header changes only when the window needs something drawn that it can't say.
 *
 * Every function is called on the thread that called lode_init, which must be the process's main
 * thread: AppKit requires it.
 */
#ifndef LODE_H
#define LODE_H

#include <stdint.h>

/* Raised with any change to a struct or a function here. The managed side refuses a library whose
 * version is not the one it was built against, rather than read a struct laid out another way. */
#define LODE_VERSION 1

/* A string in the blob beside it, as UTF-8 with no terminator. Length 0 is no string. */
typedef struct LodeString {
    int32_t offset;
    int32_t length;
} LodeString;

typedef enum LodeItemKind {
    /* The rectangle filled, with corners of radius. */
    LODE_ITEM_FILL = 0,
    /* The rectangle's edge, one point wide, inside it. */
    LODE_ITEM_STROKE = 1,
    /* text, in font, on one line, centred down the rectangle and cut short with an ellipsis
     * where it is wider. */
    LODE_ITEM_TEXT = 2,
    /* The SF Symbol named by text, in color, fitted inside the rectangle. */
    LODE_ITEM_SYMBOL = 3,
    /* The icon Finder shows for the file or folder at the path in text. */
    LODE_ITEM_FILE_ICON = 4
} LodeItemKind;

typedef enum LodeFont {
    LODE_FONT_BODY = 0,
    LODE_FONT_BOLD = 1,
    LODE_FONT_SMALL = 2,
    LODE_FONT_COUNT = 3
} LodeFont;

typedef enum LodeItemFlags {
    LODE_TEXT_CENTER = 1,
    LODE_TEXT_RIGHT = 2,
    /* Cut short in the middle rather than at the end, as a file's name is, so its extension
     * still shows. */
    LODE_TEXT_TRUNCATE_MIDDLE = 4,
    /* Drawn at half strength, as a hidden file's icon is. For LODE_ITEM_FILE_ICON. */
    LODE_ITEM_DIMMED = 8
} LodeItemFlags;

typedef struct LodeItem {
    int32_t kind;
    float x;
    float y;
    float width;
    float height;
    /* 0xAARRGGBB. */
    uint32_t color;
    LodeString text;
    int32_t font;
    int32_t flags;
    float radius;
} LodeItem;

/* A scrollbar, over what the items draw. top, visible and total are in points: how far down
 * what it scrolls starts, how much of it shows, and how much there is. */
typedef struct LodeScroller {
    int32_t id;
    float x;
    float y;
    float width;
    float height;
    int32_t top;
    int32_t visible;
    int32_t total;
} LodeScroller;

/* Text shown when the pointer rests in the rectangle. */
typedef struct LodeTip {
    float x;
    float y;
    float width;
    float height;
    LodeString text;
} LodeTip;

typedef struct LodeScreen {
    /* Changes with what is drawn. A screen presented with the generation of the one before is
     * not decoded or drawn again. */
    int32_t generation;
    const uint8_t* strings;
    int32_t strings_length;
    const LodeItem* items;
    int32_t item_count;
    const LodeScroller* scrollers;
    int32_t scroller_count;
    const LodeTip* tips;
    int32_t tip_count;
    LodeString title;
    /* 0xAARRGGBB, behind every item. */
    uint32_t background;
    /* Whether the controls AppKit draws, the scrollbars and menus, are dark. */
    int32_t dark;
} LodeScreen;

typedef enum LodeEventKind {
    LODE_EVENT_MOUSE_DOWN = 1,
    LODE_EVENT_MOUSE_UP = 2,
    LODE_EVENT_MOUSE_DRAGGED = 3,
    /* The secondary button, or the primary with Control held. */
    LODE_EVENT_RIGHT_DOWN = 4,
    /* id is the key's virtual key code and text what it typed, if anything. */
    LODE_EVENT_KEY = 5,
    /* amount is how far, down positive: in points where precise is set, as a trackpad reports
     * it, otherwise in lines, as a wheel does. */
    LODE_EVENT_WHEEL = 6,
    /* The scrollbar id was moved, to show from value points down. */
    LODE_EVENT_SCROLL_TO = 7,
    /* A menu bar item was picked: id is its own. */
    LODE_EVENT_COMMAND = 8,
    /* The window's close button. The managed side decides what it means. */
    LODE_EVENT_CLOSE = 9,
    /* Quit, from the menu or the Dock. */
    LODE_EVENT_QUIT = 10
} LodeEventKind;

typedef enum LodeModifiers {
    LODE_MODIFIER_SHIFT = 1,
    LODE_MODIFIER_CONTROL = 2,
    LODE_MODIFIER_OPTION = 4,
    LODE_MODIFIER_COMMAND = 8
} LodeModifiers;

typedef struct LodeEvent {
    int32_t kind;
    int32_t id;
    float x;
    float y;
    /* 2 for the second press of a double click. */
    int32_t clicks;
    int32_t modifiers;
    int32_t value;
    float amount;
    int32_t precise;
    LodeString text;
} LodeEvent;

/* Where the window is, in the top left origin coordinates of the primary display. */
typedef struct LodePlacement {
    int32_t x;
    int32_t y;
    int32_t width;
    int32_t height;
    int32_t known;
} LodePlacement;

typedef struct LodeInput {
    /* The content's size, in points. */
    float width;
    float height;
    /* Where the pointer is, or -1 for both while it is outside the content or the window is not
     * the one in front. A state, sampled at each poll, rather than an event. */
    float pointer_x;
    float pointer_y;
    /* Whether the system's appearance is dark, for a theme that follows it. */
    int32_t system_dark;
    int32_t minimized;
    LodePlacement placement;
    /* What happened since the last poll, oldest first. They and strings stay valid until the
     * next call to lode_poll_input. */
    const LodeEvent* events;
    int32_t event_count;
    const uint8_t* strings;
    int32_t strings_length;
} LodeInput;

/* The ids of menu items the renderer acts on itself, sending whatever has the keyboard the
 * platform's own action. The window's content answers copy and select all with a
 * LODE_EVENT_COMMAND of the same id; a text box in a prompt takes them all as it would in any
 * app. Every other id is the managed side's own, and must be positive. */
typedef enum LodeStandardCommand {
    LODE_COMMAND_CUT = -1,
    LODE_COMMAND_COPY = -2,
    LODE_COMMAND_PASTE = -3,
    LODE_COMMAND_SELECT_ALL = -4,
    LODE_COMMAND_HIDE = -5,
    LODE_COMMAND_QUIT = -6,
    LODE_COMMAND_MINIMIZE = -7
} LodeStandardCommand;

typedef enum LodeMenuFlags {
    LODE_MENU_SEPARATOR = 1,
    /* Read for a menu shown by lode_popup_menu only. In the menu bar AppKit greys an item
     * nothing would answer, as it does in any app. */
    LODE_MENU_DISABLED = 2,
    LODE_MENU_CHECKED = 4
} LodeMenuFlags;

/* One item of a menu, listed parents before children. */
typedef struct LodeMenuItem {
    /* 0 for one that only holds a submenu. */
    int32_t id;
    /* The index of the item whose submenu this is in, or -1 for one at the top: in the menu bar,
     * the menus themselves. */
    int32_t parent;
    int32_t flags;
    LodeString title;
    /* The key that picks it with Command held, and what else is held: LODE_MODIFIER_SHIFT,
     * LODE_MODIFIER_OPTION or LODE_MODIFIER_CONTROL. Read for the menu bar only. */
    LodeString key;
    int32_t key_modifiers;
} LodeMenuItem;

typedef void (*LodeSessionEnd)(void);
typedef void (*LodeResized)(float width, float height);

#ifndef LODE_TYPES_ONLY

#ifdef __cplusplus
extern "C" {
#endif

/* LODE_VERSION as the library was built. Callable before lode_init. */
int32_t lode_version(void);

/* Makes the application, its menu bar and the window, and shows it. The first menu listed is the
 * application's own, which AppKit titles. 1 once the window is up. */
int32_t lode_init(
    int32_t width,
    int32_t height,
    const char* title,
    const LodePlacement* placement,
    const LodeMenuItem* menu,
    int32_t menu_count,
    const uint8_t* menu_strings,
    int32_t menu_strings_length);

/* Draws the screen, if its generation is new, then hands waiting events to AppKit and waits out
 * what is left of a frame, returning early once one leaves something for lode_poll_input. */
int32_t lode_present(const LodeScreen* screen);

void lode_poll_input(LodeInput* input);

/* Called as the window is resized, with the content's new size. AppKit follows a drag of the
 * window's edge in a loop of its own, inside lode_present, so nothing presents a screen for the
 * new size until the drag ends: this is where the managed side lays one out and hands it to
 * lode_draw, so the window is drawn at each size the drag passes through. */
void lode_on_resize(LodeResized resized);

/* Draws the screen and returns, with no events handed to AppKit. For the lode_on_resize
 * callback, which runs inside lode_present. */
int32_t lode_draw(const LodeScreen* screen);

/* How wide text is in font, in points, and how tall a line of it. Callable before lode_init. */
float lode_measure(const uint8_t* text, int32_t length, int32_t font);
float lode_line_height(int32_t font);

/* How wide a scrollbar is. Callable before lode_init. */
float lode_scroller_width(void);

/* Shows a menu at a point of the content and waits for it. The id picked, or 0 for none. */
int32_t lode_popup_menu(
    const LodeMenuItem* items,
    int32_t count,
    const uint8_t* strings,
    int32_t strings_length,
    float x,
    float y);

/* Asks a question and waits for the answer. buttons is their titles, a line each, the first the
 * default. The index of the one pressed. */
int32_t lode_alert(const char* title, const char* message, const char* buttons, int32_t warning);

/* Asks for a line of text and waits for it. The number of bytes written to buffer, as UTF-8 with
 * no terminator, or -1 when cancelled or when it would not fit. */
int32_t lode_prompt(
    const char* title,
    const char* message,
    const char* initial,
    const char* accept,
    uint8_t* buffer,
    int32_t buffer_length);

/* Moves a file or folder to the Trash. 1 when moved. */
int32_t lode_trash(const char* path);

void lode_set_clipboard(const char* text);

/* Brings the window to the front, restoring it if it is minimized. */
void lode_focus(void);

/* Draws a screen to a PNG file instead of the window, at one pixel a point. Needs no lode_init,
 * so it can run with nobody logged in. 1 when written. */
int32_t lode_capture(const LodeScreen* screen, int32_t width, int32_t height, const char* png_path);

/* Called at a logout, restart or shutdown, from inside lode_present, after which the process is
 * ended: the last chance to save. */
void lode_on_session_end(LodeSessionEnd ended);

void lode_shutdown(void);

#ifdef __cplusplus
}
#endif

#endif

#endif
