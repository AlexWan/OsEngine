using System;
using System.Collections.Generic;
using System.Globalization;

namespace OsEngine.Market.Servers.Entity
{
    /// <summary>
    /// server parameters
    /// параметр для сервера
    /// </summary>
    public interface IServerParameter
    {
        string Name { get; set; }

        string GetStringToSave();

        void LoadFromStr(string str);

        ServerParameterType Type { get; }

        string Comment { get; set; }

        event Action ValueChange;
    }

    /// <summary>
    /// parameter type for server
    /// тип параметра для сервера
    /// </summary>
    public enum ServerParameterType
    {
        String,
        Bool,
        Int,
        Decimal,
        Path,
        Password,
        Enum,
        Button
    }

    /// <summary>
    /// string server parameter
    /// строковый параметр сервера
    /// </summary>
    public class ServerParameterString : IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set { _name = value.Replace("^",""); }
        }

        private string _name;

        public string Value
        {
            get { return _value; }
            set
            {
                if (value == _value)
                {
                    return;
                }
                _value = value.Replace("^", "");
                if (ValueChange != null)
                {
                    ValueChange();
                }
            }
        }

        private string _value;

        public string GetStringToSave()
        {
            return Type + "^" + Name + "^" + Value;
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
            _value = values[2];
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.String; }
        }

        public string Comment{ get; set; }

        public event Action ValueChange;
    }

    /// <summary>
    /// decimal server parameter
    /// децимал параметр сервера
    /// </summary>
    public class ServerParameterDecimal : IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set { _name = value.Replace("^", ""); }
        }

        private string _name;

        public decimal Value
        {
            get { return _value; }
            set
            {
                if (value == _value)
                {
                    return;
                }
                _value = value;
                if (ValueChange != null)
                {
                    ValueChange();
                }
            }
        }

        private decimal _value;

        public string GetStringToSave()
        {
            return  Type + "^" + Name + "^" + Value.ToString(CultureInfo.InvariantCulture);
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
            // strict Float style: Convert.ToDecimal adds AllowThousands and silently eats group separators of hand-edited comma rows
            _value = decimal.Parse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.Decimal; }
        }

        public string Comment { get; set; }

        public event Action ValueChange;
    }

    /// <summary>
    /// int server parameter
    /// интовый параметр сервера
    /// </summary>
    public class ServerParameterInt : IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set { _name = value.Replace("^", ""); }
        }

        private string _name;

        public int Value
        {
            get { return _value; }
            set
            {
                if (value == _value)
                {
                    return;
                }
                _value = value;
                if (ValueChange != null)
                {
                    ValueChange();
                }
            }
        }

        private int _value;

        public string GetStringToSave()
        {
            return  Type + "^" + Name + "^" + Value;
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
            _value = Convert.ToInt32(values[2]);
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.Int; }
        }

        public string Comment { get; set; }

        public event Action ValueChange;
    }

    /// <summary>
    /// bool server parameter
    /// белевый параметр сервера
    /// </summary>
    public class ServerParameterBool : IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set { _name = value.Replace("^", ""); }
        }

        private string _name;

        public bool Value
        {
            get { return _value; }
            set
            {
                if (value == _value)
                {
                    return;
                }
                _value = value;
                if (ValueChange != null)
                {
                    ValueChange();
                }
            }
        }

        private bool _value;

        public string GetStringToSave()
        {
            return  Type + "^" + Name + "^" + Value;
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
            _value = Convert.ToBoolean(values[2]);
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.Bool; }
        }

        public string Comment { get; set; }

        public event Action ValueChange;
    }

    /// <summary>
    /// password server parameter
    /// парольный параметр сервера
    /// </summary>
    public class ServerParameterPassword : IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set { _name = value.Replace("^", ""); }
        }

        private string _name;

        public string Value
        {
            get { return _value; }
            set
            {
                if (value == _value)
                {
                    return;
                }
                _value = value.Replace("^", "");
                if (ValueChange != null)
                {
                    ValueChange();
                }
            }
        }

        private string _value;

        public string GetStringToSave()
        {
            return Type + "^" + Name + "^" + Value;
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
            _value = values[2];
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.Password; }
        }

        public string Comment { get; set; }

        public event Action ValueChange;
    }

    /// <summary>
    /// path to file server parameter
    /// путь к папке параметр сервера
    /// </summary>
    public class ServerParameterPath : IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set
            {
                _name = value.Replace("^", "");
            }
        }

        private string _name;

        public string Value
        {
            get { return _value; }
            set
            {
                if (value == _value)
                {
                    return;
                }
                _value = value.Replace("^", "");
                if (ValueChange != null)
                {
                    ValueChange();
                }
            }
        }

        private string _value;

        public string GetStringToSave()
        {
            return Type + "^" + Name + "^" + Value;
        }

        public void ShowPathDialog()
        {
            System.Windows.Forms.FolderBrowserDialog myDialog = new System.Windows.Forms.FolderBrowserDialog();
            myDialog.ShowDialog();

            if (myDialog.SelectedPath != "") // if anything is selected / если хоть что-то выбрано
            {
                Value = myDialog.SelectedPath;
            }
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
            _value = values[2];
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.Path; }
        }

        public string Comment { get; set; }

        public event Action ValueChange;
    }

    /// <summary>
    /// enum server parameter
    /// перечисление
    /// </summary>
    public class ServerParameterEnum: IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set { _name = value.Replace("^", ""); }
        }

        private string _name;

        public List<string> EnumValues;

        public string Value
        {
            get { return _value; }
            set
            {
                if (value == _value)
                {
                    return;
                }

                if (EnumValues != null &&
                    EnumValues.Find(str => str == value) == null)
                {
                    return;
                }

                _value = value.Replace("^", "");

                if (ValueChange != null)
                {
                    ValueChange();
                }
            }
        }

        private string _value;

        public string GetStringToSave()
        {
            return Type + "^" + Name + "^" + Value;
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
            _value = values[2];
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.Enum; }
        }

        public string Comment { get; set; }

        public event Action ValueChange;

    }

    /// <summary>
    /// string server parameter
    /// строковый параметр сервера
    /// </summary>
    public class ServerParameterButton : IServerParameter
    {
        public string Name
        {
            get { return _name; }
            set { _name = value.Replace("^", ""); }
        }

        private string _name;

        public string GetStringToSave()
        {
            return Type + "^" + Name;
        }

        public void LoadFromStr(string value)
        {
            string[] values = value.Split('^');
            _name = values[1];
        }

        public ServerParameterType Type
        {
            get { return ServerParameterType.Button; }
        }

        public event Action ValueChange { add { } remove { } }

        public void ActivateButtonClick()
        {
            UserClickButton?.Invoke();
        }

        public string Comment { get; set; }

        public event Action UserClickButton;
    }
}