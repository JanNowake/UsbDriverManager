#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace UsbDriverManager
{
    public partial class SnapshotWindow : Window
    {
        private List<DriverSnapshot> _snapshots;
        public DriverSnapshot? SelectedSnapshot { get; private set; }

        public SnapshotWindow(List<DriverSnapshot> snapshots)
        {
            InitializeComponent();
            _snapshots = snapshots;
            LvSnapshots.ItemsSource = _snapshots;
        }

        /// <summary>
        /// 删除单条记录（静音处理，直接删除）
        /// </summary>
        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is DriverSnapshot snap)
            {
                // 【核心修改】去除了 MessageBox，直接静默删除
                if (DriverSnapshot.DeleteSpecificSnapshot(snap))
                {
                    _snapshots.Remove(snap);
                    LvSnapshots.ItemsSource = null;
                    LvSnapshots.ItemsSource = _snapshots;
                }
            }
        }

        private void BtnRollback_Click(object sender, RoutedEventArgs e)
        {
            if (LvSnapshots.SelectedItem is DriverSnapshot selected)
            {
                SelectedSnapshot = selected;
                this.DialogResult = true;
                this.Close();
            }
            else
            {
                MessageBox.Show("请先在列表中点击选中一条快照记录！", "提示");
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }
    }
}