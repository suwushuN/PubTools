using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PIVReminder.Models
{

    using System;

    /// <summary>
    /// WaferMap 控件的基本功能示例。
    /// </summary>
    public class WaferMapManager
    {
        #region 字段 Field
       
        /// <summary>
        /// 只用于内部的私有字段
        /// </summary>
        private string _isInner;


        #endregion

        #region 属性 Property 私有字段和公有字段放到一起。



        /// <summary>
        /// 用于外部判断 简写版本
        /// </summary>
        public string IsUsing { get; set; }

        /// <summary>
        /// 当前缩放倍率。
        /// </summary>
        private double _zoomFactor = 1.0;

        /// <summary>
        /// 获取或设置当前缩放倍率。
        /// </summary>
        public double ZoomFactor
        {
            get => _zoomFactor;
            set
            {
                if (value <= 0)
                    throw new ArgumentOutOfRangeException(nameof(value));

                _zoomFactor = value;
            }
        }
        /// <summary>
        /// 当前是否处于拖动状态。
        /// </summary>
        private bool _isDragging;
        /// <summary>
        /// 获取当前是否正在拖动。
        /// 仅供类内部使用。
        /// </summary>
        private bool IsDragging
        {
            get => _isDragging;
            set => _isDragging = value;
        }

        #endregion

        #region 构造函数 Constructor

        /// <summary>
        /// 初始化 WaferMapManager。
        /// </summary>
        public WaferMapManager()
        {
            _zoomFactor = 1.0;
            _isDragging = false;
        }

        #endregion

        #region 方法 Method

        /// <summary>
        /// 恢复默认视图。
        /// </summary>
        public void ResetView()
        {
            ZoomFactor = 1.0;
            IsDragging = false;
        }

        /// <summary>
        /// 开始拖动。
        /// </summary>
        public void StartDrag()
        {
            IsDragging = true;
        }

        /// <summary>
        /// 结束拖动。
        /// </summary>
        public void EndDrag()
        {
            IsDragging = false;
        }

        /// <summary>
        /// 计算两个数值之间的差值。
        /// </summary>
        /// <param name="firstValue">第一个数值。</param>
        /// <param name="secondValue">第二个数值。</param>
        /// <returns>两个数值之间的绝对差值。</returns>
        public static double CalculateDistance(
            double firstValue,
            double secondValue)
        {
            return Math.Abs(firstValue - secondValue);
        }

        #endregion
    }


}
