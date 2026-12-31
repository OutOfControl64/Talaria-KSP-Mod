using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Talaria {

// Minimal JSON reader (RFC 8259). Objects become Dictionary<string, object>,
// arrays List<object>, numbers double, plus string, bool and null. KSP ships
// no JSON library we can rely on, and the files we read are small.
internal static class JsonReader {
  // Objects and arrays nested deeper than this are refused: the reader is
  // recursive, and a stack overflow cannot be caught (it would end KSP).
  public const int MaxDepth = 64;

  public static object Parse(string text) {
    var parser = new Parser(text);
    parser.SkipWhitespace();
    object value = parser.ReadValue();
    parser.SkipWhitespace();
    if (!parser.AtEnd) {
      throw parser.Error("unexpected trailing characters");
    }
    return value;
  }

  private sealed class Parser {
    public Parser(string text) {
      text_ = text ?? throw new ArgumentNullException(nameof(text));
    }

    public bool AtEnd => position_ >= text_.Length;

    public FormatException Error(string message) =>
        new FormatException($"JSON: {message} at offset {position_}");

    public void SkipWhitespace() {
      while (!AtEnd && (text_[position_] == ' ' || text_[position_] == '\t' ||
                        text_[position_] == '\n' || text_[position_] == '\r' ||
                        text_[position_] == '﻿')) {
        ++position_;
      }
    }

    public object ReadValue() {
      if (AtEnd) {
        throw Error("unexpected end of input");
      }
      switch (text_[position_]) {
        case '{':
        case '[': {
          if (depth_ >= MaxDepth) {
            throw Error("nested too deeply");
          }
          ++depth_;
          object value = text_[position_] == '{' ? (object)ReadObject()
                                                 : ReadArray();
          --depth_;
          return value;
        }
        case '"':
          return ReadString();
        case 't':
          Expect("true");
          return true;
        case 'f':
          Expect("false");
          return false;
        case 'n':
          Expect("null");
          return null;
        default:
          return ReadNumber();
      }
    }

    private Dictionary<string, object> ReadObject() {
      var result = new Dictionary<string, object>();
      ++position_;  // '{'
      SkipWhitespace();
      if (TryConsume('}')) {
        return result;
      }
      while (true) {
        SkipWhitespace();
        if (AtEnd || text_[position_] != '"') {
          throw Error("expected a member name");
        }
        string name = ReadString();
        SkipWhitespace();
        if (!TryConsume(':')) {
          throw Error("expected ':'");
        }
        SkipWhitespace();
        result[name] = ReadValue();
        SkipWhitespace();
        if (TryConsume('}')) {
          return result;
        }
        if (!TryConsume(',')) {
          throw Error("expected ',' or '}'");
        }
      }
    }

    private List<object> ReadArray() {
      var result = new List<object>();
      ++position_;  // '['
      SkipWhitespace();
      if (TryConsume(']')) {
        return result;
      }
      while (true) {
        SkipWhitespace();
        result.Add(ReadValue());
        SkipWhitespace();
        if (TryConsume(']')) {
          return result;
        }
        if (!TryConsume(',')) {
          throw Error("expected ',' or ']'");
        }
      }
    }

    private string ReadString() {
      var result = new StringBuilder();
      ++position_;  // '"'
      while (true) {
        if (AtEnd) {
          throw Error("unterminated string");
        }
        char c = text_[position_++];
        if (c == '"') {
          return result.ToString();
        }
        if (c < 0x20) {
          throw Error("control character in string");
        }
        if (c != '\\') {
          result.Append(c);
          continue;
        }
        if (AtEnd) {
          throw Error("unterminated escape");
        }
        char escape = text_[position_++];
        switch (escape) {
          case '"': result.Append('"'); break;
          case '\\': result.Append('\\'); break;
          case '/': result.Append('/'); break;
          case 'b': result.Append('\b'); break;
          case 'f': result.Append('\f'); break;
          case 'n': result.Append('\n'); break;
          case 'r': result.Append('\r'); break;
          case 't': result.Append('\t'); break;
          case 'u':
            if (position_ + 4 > text_.Length ||
                !ushort.TryParse(text_.Substring(position_, 4),
                                 NumberStyles.AllowHexSpecifier,
                                 CultureInfo.InvariantCulture,
                                 out ushort code)) {
              throw Error("bad \\u escape");
            }
            result.Append((char)code);
            position_ += 4;
            break;
          default:
            throw Error("bad escape");
        }
      }
    }

    private double ReadNumber() {
      int start = position_;
      if (!AtEnd && text_[position_] == '-') {
        ++position_;
      }
      while (!AtEnd && "0123456789.eE+-".IndexOf(text_[position_]) >= 0) {
        ++position_;
      }
      string token = text_.Substring(start, position_ - start);
      if (token.Length == 0 ||
          !double.TryParse(token, NumberStyles.Float,
                           CultureInfo.InvariantCulture, out double value)) {
        position_ = start;
        throw Error("bad value");
      }
      return value;
    }

    private void Expect(string literal) {
      if (string.CompareOrdinal(text_, position_, literal, 0,
                                literal.Length) != 0) {
        throw Error("bad literal");
      }
      position_ += literal.Length;
    }

    private bool TryConsume(char c) {
      if (!AtEnd && text_[position_] == c) {
        ++position_;
        return true;
      }
      return false;
    }

    private readonly string text_;
    private int position_;
    private int depth_;
  }
}

}  // namespace Talaria
