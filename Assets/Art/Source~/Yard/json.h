#pragma once
#include <cstdio>
#include <cstdlib>
#include <fstream>
#include <initializer_list>
#include <sstream>
#include <string>
#include <utility>
#include <vector>
#include "vec.h"

[[noreturn]] inline void refuse(const std::string& why)
{
    fprintf(stderr, "refused: %s\n", why.c_str());
    exit(2);
}

// As much of JSON as a definition of the game may use.
struct Json
{
    enum Kind { None, Number, Text, List, Object } kind = None;
    double number = 0;
    std::string text;
    std::vector<Json> list;
    std::vector<std::pair<std::string, Json>> fields;

    const Json* find(const std::string& name) const
    {
        for (auto& field : fields) if (field.first == name) return &field.second;
        return nullptr;
    }

    double num(const std::string& name, double other = 0) const
    {
        auto f = find(name);
        if (f && f->kind != Number) refuse(name + " is no number");
        return f ? f->number : other;
    }

    std::string word(const std::string& name) const
    {
        auto f = find(name);
        if (f && f->kind != Text) refuse(name + " is no text");
        return f ? f->text : "";
    }

    const std::vector<Json>& items(const std::string& name) const
    {
        static const std::vector<Json> nothing;
        auto f = find(name);
        return f ? f->list : nothing;
    }

    std::vector<float> nums(const std::string& name) const
    {
        std::vector<float> numbers;
        for (auto& item : items(name))
        {
            if (item.kind != Number) refuse(name + " holds something else than numbers");
            numbers.push_back((float)item.number);
        }
        return numbers;
    }

    V vec(const std::string& name) const
    {
        auto v = nums(name);
        if (!v.empty() && v.size() != 3) refuse(name + " needs 3 numbers");
        return v.empty() ? V{0, 0, 0} : V{v[0], v[1], v[2]};
    }

    // A field that is not known is refused by name, as in the game.
    void only(const std::string& where, std::initializer_list<const char*> names) const
    {
        for (auto& field : fields)
        {
            bool known = false;
            for (auto name : names) known |= field.first == name;
            if (!known) refuse(where + " has an unknown field " + field.first);
        }
    }
};

class JsonFile
{
public:
    static Json read(const std::string& path)
    {
        std::ifstream file(path, std::ios::binary);
        if (!file) refuse("no file " + path);
        std::stringstream all;
        all << file.rdbuf();
        JsonFile reader(all.str(), path);
        Json value = reader.value();
        reader.skip();
        if (reader._at != reader._text.size()) reader.wrong("the end");
        return value;
    }

private:
    std::string _text, _path;
    size_t _at = 0;

    JsonFile(std::string text, std::string path) : _text(std::move(text)), _path(std::move(path)) {}

    [[noreturn]] void wrong(const std::string& expected) const
    {
        refuse(_path + ", line " + std::to_string(1 + std::count(_text.begin(), _text.begin() + _at, '\n')) + ": expected " + expected);
    }

    void skip()
    {
        while (_at < _text.size() && isspace((unsigned char)_text[_at])) _at++;
    }

    bool take(char c)
    {
        skip();
        const bool there = _at < _text.size() && _text[_at] == c;
        _at += there;
        return there;
    }

    void expect(char c)
    {
        if (!take(c)) wrong(std::string(1, c));
    }

    std::string word()
    {
        expect('"');
        const size_t end = _text.find('"', _at);
        if (end == std::string::npos) wrong("the end of a text");
        std::string found = _text.substr(_at, end - _at);
        _at = end + 1;
        return found;
    }

    Json value()
    {
        Json made;
        skip();
        if (take('{'))
        {
            made.kind = Json::Object;
            if (take('}')) return made;
            do
            {
                std::string name = word();
                expect(':');
                if (made.find(name)) wrong("the field " + name + " only once");
                Json inner = value();
                made.fields.emplace_back(std::move(name), std::move(inner));
            }
            while (take(','));
            expect('}');
        }
        else if (take('['))
        {
            made.kind = Json::List;
            if (take(']')) return made;
            do made.list.push_back(value()); while (take(','));
            expect(']');
        }
        else if (_at < _text.size() && _text[_at] == '"')
        {
            made.kind = Json::Text;
            made.text = word();
        }
        else
        {
            char* end;
            made.kind = Json::Number;
            made.number = strtod(_text.c_str() + _at, &end);
            if (end == _text.c_str() + _at) wrong("a value");
            _at = end - _text.c_str();
        }
        return made;
    }
};
